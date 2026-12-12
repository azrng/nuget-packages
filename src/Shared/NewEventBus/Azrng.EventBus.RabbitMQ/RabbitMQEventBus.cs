using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Polly.Retry;

namespace Azrng.EventBus.RabbitMQ;

/// <summary>
/// RabbitMQ 事件总线，由宿主管理连接及消费生命周期。
/// </summary>
public sealed class RabbitMQEventBus : EventBusBase, IDistributedEventBus, IDisposable, IHostedService
{
    private readonly ResiliencePipeline _pipeline;
    private readonly IServiceProvider _serviceProvider;
    private readonly RabbitmqEventBusOptions _options;
    private readonly CancellationTokenSource _stoppingCts = new();
    private readonly CancellationToken _stopping;
    private volatile TaskCompletionSource<RabbitMQPublisher> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _loop;
    private int _disposed;

    /// <summary>使用宿主服务、连接选项与订阅信息初始化事件总线。</summary>
    public RabbitMQEventBus(IServiceProvider serviceProvider, IOptions<RabbitmqEventBusOptions> options,
                            IOptions<EventBusSubscriptionInfo> subscriptionOptions)
        : base(serviceProvider.GetRequiredService<ILogger<RabbitMQEventBus>>(), subscriptionOptions)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _stopping = _stoppingCts.Token;
        _pipeline = CreateResiliencePipeline(_options.RetryCount);
    }

    /// <summary>
    /// 等待本地拓扑就绪后发布事件，收到代理确认且未退回时完成。超时或断线重试可能产生重复投递。
    /// </summary>
    /// <param name="event">要发布的事件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">消息未路由到任何队列。</exception>
    /// <exception cref="TimeoutException">等待就绪或确认超时。</exception>
    public async Task PublishAsync(IntegrationEvent @event, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        cancellationToken.ThrowIfCancellationRequested();
        _stopping.ThrowIfCancellationRequested();
        var routingKey = @event.GetType().Name;
        var body = SerializeMessageToUtf8Bytes(@event);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stopping);
        linked.CancelAfter(TimeSpan.FromMinutes(1));
        try
        {
            await _pipeline.ExecuteAsync(async ct =>
            {
                var publisher = await _ready.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                await publisher.PublishAsync(routingKey, @event.Id, body, ct).ConfigureAwait(false);
            }, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && !_stopping.IsCancellationRequested)
        {
            throw new TimeoutException($"RabbitMQ 发布事件 {routingKey} 超过一分钟", ex);
        }
    }

    /// <summary>在后台建立连接，允许代理晚于应用启动。</summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _loop ??= Task.Run(RunConsumerLoopAsync);
        return Task.CompletedTask;
    }

    /// <summary>取消处理器与发布重试，等待连接释放，遵守宿主停机期限。</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_stopping.IsCancellationRequested)
        {
            _stoppingCts.Cancel();
        }

        if (_loop != null)
        {
            await _loop.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>终止后台服务。容器可能通过多个服务注册释放同一实例。</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _stoppingCts.Cancel();
            _stoppingCts.Dispose();
        }
    }

    private async Task RunConsumerLoopAsync()
    {
        var factory = _serviceProvider.GetRequiredService<IConnectionFactory>();
        var attempt = 0;
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                var shutdown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                connection.ConnectionShutdown += (_, _) => shutdown.TrySetResult();
                channel.ModelShutdown += (_, _) => shutdown.TrySetResult();
                channel.CallbackException += (_, args) =>
                {
                    Logger.LogWarning(args.Exception, "RabbitMQ 消费通道异常，准备重连");
                    shutdown.TrySetResult();
                };

                channel.ExchangeDeclare(_options.ExchangeName, ExchangeType.Direct, durable: true);
                if (SubscriptionInfo.EventTypes.Count > 0)
                {
                    StartConsuming(channel, shutdown);
                }

                // 绑定完成前不允许发布，避免首次启动时向尚未就绪的队列发送消息。
                await using var publisher = new RabbitMQPublisher(connection, _options.ExchangeName);
                _ready.TrySetResult(publisher);
                attempt = 0;
                try
                {
                    await shutdown.Task.WaitAsync(_stopping).ConfigureAwait(false);
                }
                finally
                {
                    _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                break;
            }
            catch (OperationInterruptedException ex) when (ex.ShutdownReason?.ReplyCode is 403 or 406)
            {
                // 权限不足或声明与现有资源冲突，原样重试无法恢复。
                Logger.LogCritical(ex, "RabbitMQ 拓扑声明失败，请检查权限和交换机、队列参数");
                _ready.TrySetException(ex);
                break;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "RabbitMQ 建立连接或声明拓扑失败");
            }

            if (_stopping.IsCancellationRequested)
            {
                break;
            }

            var delay = TimeSpan.FromSeconds(Math.Min(1 << Math.Min(attempt++, 6), 60));
            Logger.LogWarning("RabbitMQ 连接、通道或消费者已中断，{Delay} 秒后重连", delay.TotalSeconds);
            try
            {
                await Task.Delay(delay, _stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private void StartConsuming(IModel channel, TaskCompletionSource shutdown)
    {
        channel.ExchangeDeclare(_options.DeadLetterExchangeName, ExchangeType.Fanout, durable: true);
        channel.QueueDeclare(_options.DeadLetterQueueName, durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind(_options.DeadLetterQueueName, _options.DeadLetterExchangeName, string.Empty);
        channel.QueueDeclare(_options.SubscriptionClientName, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object>
            {
                ["x-dead-letter-exchange"] = _options.DeadLetterExchangeName
            });

        foreach (var eventName in SubscriptionInfo.EventTypes.Keys)
        {
            channel.QueueBind(_options.SubscriptionClientName, _options.ExchangeName, eventName);
        }

        channel.BasicQos(0, _options.PrefetchCount, global: false);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ConsumerCancelled += (_, _) =>
        {
            shutdown.TrySetResult();
            return Task.CompletedTask;
        };
        consumer.Received += (_, args) => OnMessageReceivedAsync(channel, args);
        channel.BasicConsume(_options.SubscriptionClientName, autoAck: false, consumer);
    }

    private async Task OnMessageReceivedAsync(IModel channel, BasicDeliverEventArgs args)
    {
        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        bool success;
        try
        {
            success = await ProcessEventAsync(args.RoutingKey, args.Body).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            // 保留未确认状态，关闭通道后由代理重新投递。
            return;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "RabbitMQ 事件 {EventName} 处理失败", args.RoutingKey);
            success = false;
        }

        // 确认操作本身失败时不能再发第二个 nack，由通道关闭触发重投。
        if (!channel.IsOpen || _stopping.IsCancellationRequested)
        {
            return;
        }

        if (success)
        {
            channel.BasicAck(args.DeliveryTag, multiple: false);
        }
        else
        {
            Logger.LogWarning("RabbitMQ 事件 {EventName} 处理失败，转入死信队列", args.RoutingKey);
            channel.BasicNack(args.DeliveryTag, multiple: false, requeue: false);
        }
    }

    private async Task<bool> ProcessEventAsync(string eventName, ReadOnlyMemory<byte> body)
    {
        if (!SubscriptionInfo.EventTypes.TryGetValue(eventName, out var eventType))
        {
            Logger.LogWarning("未找到事件类型 {EventName}", eventName);
            return false;
        }

        var message = DeserializeMessage(body.Span, eventType)
                      ?? throw new JsonException($"无法反序列化事件 {eventName}");
        await using var scope = _serviceProvider.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetKeyedServices<IIntegrationEventHandler>(eventType);
        var handled = false;
        var success = true;

        // 同一消息的处理器可能共享 DbContext 等作用域服务，串行执行并保留单个处理器的失败隔离。
        foreach (var handler in handlers)
        {
            _stopping.ThrowIfCancellationRequested();
            handled = true;
            try
            {
                await handler.Handle(message, _stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                success = false;
                Logger.LogError(ex, "事件 {EventName} 的处理器 {HandlerType} 执行失败", eventName, handler.GetType().Name);
            }
        }

        return handled && success;
    }

    private static ResiliencePipeline CreateResiliencePipeline(int retryCount)
    {
        if (retryCount == 0)
        {
            return ResiliencePipeline.Empty;
        }

        return new ResiliencePipelineBuilder().AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder()
                .Handle<BrokerUnreachableException>()
                .Handle<SocketException>()
                .Handle<IOException>()
                .Handle<TimeoutException>()
                .Handle<OperationInterruptedException>(ex => ex.ShutdownReason?.ReplyCode is not (403 or 406)),
            MaxRetryAttempts = retryCount,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            MaxDelay = TimeSpan.FromSeconds(10)
        }).Build();
    }
}
