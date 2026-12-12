using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Azrng.EventBus.InMemory;

/// <summary>
/// 进程内事件总线。处理器在各自的作用域中并行执行，共享同一个事件实例，不应修改事件。
/// </summary>
public sealed class InMemoryEventBus : EventBusBase, ILocalEventBus
{
    private readonly IServiceProvider _serviceProvider;
    private readonly HandlerFailurePolicy _failurePolicy;

    /// <summary>使用本地总线的具名订阅信息和失败策略创建进程内总线。</summary>
    public InMemoryEventBus(ILogger<InMemoryEventBus> logger, IServiceProvider serviceProvider,
                            IOptions<EventBusSubscriptionInfo> subscriptionOptions,
                            IOptions<InMemoryEventBusOptions>? options = null)
        : base(logger, subscriptionOptions)
    {
        _serviceProvider = serviceProvider;
        _failurePolicy = options?.Value.HandlerFailurePolicy ?? HandlerFailurePolicy.LogAndContinue;
    }

    /// <summary>按实际类型分发事件，等待所有已启动的处理器完成并释放作用域。</summary>
    /// <exception cref="OperationCanceledException">调用方取消了发布。</exception>
    /// <exception cref="AggregateException">使用 Throw 策略时，一个或多个处理器构造、执行或释放失败。</exception>
    public async Task PublishAsync(IntegrationEvent @event, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(@event);
        cancellationToken.ThrowIfCancellationRequested();

        var eventType = @event.GetType();
        var handlers = SubscriptionInfo.GetLocalHandlers(eventType);
        if (handlers.Count == 0)
        {
            if (Logger.IsEnabled(LogLevel.Warning))
            {
                Logger.LogWarning("No handlers registered for event {EventType}", eventType);
            }

            return;
        }

        if (Logger.IsEnabled(LogLevel.Trace))
        {
            Logger.LogTrace("Publishing InMemory event {EventId} ({EventType}) to {HandlerCount} handler(s)",
                @event.Id, eventType, handlers.Count);
        }

        // 单处理器直接等待，成功路径不分配任务数组或异常集合。
        if (handlers.Count == 1)
        {
            var failure = await InvokeAsync(handlers[0], @event, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (failure is not null)
            {
                throw new AggregateException(failure);
            }

            return;
        }

        var tasks = new Task<Exception?>[handlers.Count];
        for (var index = 0; index < handlers.Count; index++)
        {
            tasks[index] = InvokeAsync(handlers[index], @event, cancellationToken);
        }

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        List<Exception>? failures = null;
        foreach (var failure in results)
        {
            if (failure is not null)
            {
                (failures ??= []).Add(failure);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException(failures);
        }
    }

    private async Task<Exception?> InvokeAsync(Type handlerType, IntegrationEvent message, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var scope = _serviceProvider.CreateAsyncScope();
            var handler = (IIntegrationEventHandler)scope.ServiceProvider
                .GetRequiredKeyedService(handlerType, typeof(ILocalEventBus));
            await handler.Handle(message, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 调用方取消不属于业务失败，外层等待所有作用域释放后再传播取消。
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error processing event {EventId} ({EventType}) with handler {HandlerType}",
                message.Id, message.GetType(), handlerType);
            return _failurePolicy == HandlerFailurePolicy.Throw ? ex : null;
        }
    }
}
