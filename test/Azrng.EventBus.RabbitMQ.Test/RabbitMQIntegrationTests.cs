using System.Collections.Concurrent;
using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using RabbitMQ.Client;
using Xunit;

namespace Azrng.EventBus.RabbitMQ.Test;

public class RabbitMQIntegrationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static string TestUri => Environment.GetEnvironmentVariable("AZRNG_RABBITMQ_TEST_URI")
                                     ?? throw new InvalidOperationException("未配置 RabbitMQ 测试实例");

    [BrokerFact]
    public async Task LocalAndDistributedSubscriptionsShouldBeIsolatedForTheSameEvent()
    {
        await using var app = new TestApp(withLocalBus: true);
        await app.StartAsync();
        var local = new Good();
        var remote = new Good();

        await app.LocalBus.PublishAsync(local).WaitAsync(Timeout);
        Assert.Equal(local.Id, Assert.Single(app.State.Local));
        Assert.Empty(app.State.Handled);
        await app.DistributedBus.PublishAsync(remote).WaitAsync(Timeout);
        await UntilAsync(() => app.State.Handled.Contains(remote.Id));
        Assert.Equal(remote.Id, Assert.Single(app.State.Handled));
        Assert.Equal(local.Id, Assert.Single(app.State.Local));
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.DistributedBus.PublishAsync(new Unknown()));
    }

    [BrokerFact]
    public async Task PublisherOnlyServiceDeliversToSeparateSubscriberUsingConnectionString()
    {
        await using var subscriber = new TestApp();
        await subscriber.StartAsync();
        // 先确认订阅项目的队列和绑定已就绪，再从另一个服务容器发布。
        await subscriber.Bus.PublishAsync(new Good()).WaitAsync(Timeout);

        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(o =>
        {
            o.ConnectionString = TestUri;
            o.ExchangeName = subscriber.Queue + ".exchange";
            o.RetryCount = 0;
        });
        await using var publisher = services.BuildServiceProvider(true);
        var host = publisher.GetRequiredService<IHostedService>();
        await host.StartAsync(default);
        try
        {
            var message = new Good();
            await publisher.GetRequiredService<IEventBus>().PublishAsync(message).WaitAsync(Timeout);
            await UntilAsync(() => subscriber.State.Handled.Contains(message.Id));
            Assert.Equal(1u, subscriber.Admin.ConsumerCount(subscriber.Queue));
        }
        finally
        {
            await host.StopAsync(default).WaitAsync(Timeout);
        }
    }

    [BrokerFact]
    public async Task ColdStartAndConcurrentPublishesCorrelateReturns()
    {
        await using var app = new TestApp();
        await app.StartAsync();
        await app.Bus.PublishAsync(new Good()).WaitAsync(Timeout);
        var events = Enumerable.Range(0, 20).Select(_ => new Good()).ToArray();
        await Task.WhenAll(events.Select(async message =>
        {
            await app.Bus.PublishAsync(message);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                app.Bus.PublishAsync(new Unknown()));
            Assert.Contains("NO_ROUTE", error.Message);
        })).WaitAsync(Timeout);

        await UntilAsync(() => app.State.Handled.Count == events.Length + 1);
        Assert.All(events, message => Assert.Contains(message.Id, app.State.Handled));
        Assert.Equal(0u, app.Admin.MessageCount(app.DeadQueue));
    }

    [BrokerFact]
    public async Task FailureRunsRemainingHandlerAndDeadLettersOnce()
    {
        await using var app = new TestApp();
        await app.StartAsync();
        var message = new Bad();
        await app.Bus.PublishAsync(message);
        await UntilAsync(() => app.Admin.MessageCount(app.DeadQueue) == 1);
        Assert.Contains(message.Id, app.State.Handled);
        var dead = app.Admin.BasicGet(app.DeadQueue, true);
        Assert.Equal(message.Id.ToString(), dead.BasicProperties.MessageId);
        Assert.True(dead.BasicProperties.Persistent);
    }

    [BrokerFact]
    public async Task StopReleasesConnectionAndReturnsInterruptedDelivery()
    {
        await using var app = new TestApp(trackConnection: true);
        await app.StartAsync();
        await app.Bus.PublishAsync(new Slow());
        await app.State.Started.Task.WaitAsync(Timeout);
        await app.Host.StopAsync(default).WaitAsync(Timeout);
        Assert.False(app.Connection!.IsOpen);
        await UntilAsync(() => app.Admin.MessageCount(app.Queue) == 1);
        Assert.Equal(0u, app.Admin.MessageCount(app.DeadQueue));
    }

    [BrokerFact]
    public async Task RecoversAfterConnectionLossAndBrokerCancellation()
    {
        await using var app = new TestApp(trackConnection: true);
        await app.StartAsync();
        await app.Bus.PublishAsync(new Good());
        await UntilAsync(() => app.State.Handled.Count == 1);
        var first = app.Connection!;
        first.Abort();
        await UntilAsync(() => app.Connection != first && app.Admin.ConsumerCount(app.Queue) == 1);
        var second = app.Connection!;
        // 只操作本用例创建的临时队列，触发服务端取消消费者。
        app.Admin.QueueDelete(app.Queue);
        await UntilAsync(() => app.Connection != second && app.Connection?.IsOpen == true);
        var message = new Good();
        await app.Bus.PublishAsync(message);
        await UntilAsync(() => app.State.Handled.Contains(message.Id));
    }

    private static async Task UntilAsync(Func<bool> ready)
    {
        using var timeout = new CancellationTokenSource(Timeout);
        while (!ready())
        {
            await Task.Delay(25, timeout.Token);
        }
    }

    private sealed class BrokerFactAttribute : FactAttribute
    {
        public BrokerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AZRNG_RABBITMQ_TEST_URI")))
            {
                Skip = "未设置 AZRNG_RABBITMQ_TEST_URI，跳过真实 RabbitMQ 测试";
            }
        }
    }

    private sealed class TestApp : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly IConnection _adminConnection;
        public readonly string Queue = $"azrng.test.{Guid.NewGuid():N}";
        public string DeadQueue => Queue + ".dead";
        public readonly IModel Admin;
        public volatile IConnection? Connection;
        public readonly State State = new();
        public IHostedService Host => _provider.GetRequiredService<IHostedService>();
        public IEventBus Bus => _provider.GetRequiredService<IEventBus>();
        public ILocalEventBus LocalBus => _provider.GetRequiredService<ILocalEventBus>();
        public IDistributedEventBus DistributedBus => _provider.GetRequiredService<IDistributedEventBus>();

        public TestApp(bool trackConnection = false, bool withLocalBus = false)
        {
            var factory = new ConnectionFactory
            {
                Uri = new Uri(TestUri),
                DispatchConsumersAsync = true,
                AutomaticRecoveryEnabled = false
            };
            _adminConnection = factory.CreateConnection();
            Admin = _adminConnection.CreateModel();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(State);
            services.AddScoped<BusyResource>();
            if (withLocalBus)
            {
                services.AddInMemoryEventBus()
                    .AddSubscription<Good, LocalHandler>()
                    .AddSubscription<Unknown, LocalHandler>();
            }

            services.AddRabbitMqEventBus(o =>
            {
                o.ConnectionString = TestUri;
                o.SubscriptionClientName = Queue;
                o.ExchangeName = Queue + ".exchange";
                o.DeadLetterExchangeName = Queue + ".dlx";
                o.DeadLetterQueueName = DeadQueue;
                o.RetryCount = 0;
            })
            .AddSubscription<Good, First>()
            .AddSubscription<Good, Last>()
            .AddSubscription<Bad, Failing>()
            .AddSubscription<Bad, LastBad>()
            .AddSubscription<Slow, Blocking>();
            if (trackConnection)
            {
                var tracking = new Mock<IConnectionFactory>();
                tracking.Setup(f => f.CreateConnection()).Returns(() => Connection = factory.CreateConnection());
                services.AddSingleton(tracking.Object);
            }

            _provider = services.BuildServiceProvider(true);
        }

        public Task StartAsync() => Host.StartAsync(default);

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Host.StopAsync(default).WaitAsync(Timeout);
                await _provider.DisposeAsync();
            }
            finally
            {
                using (_adminConnection)
                using (Admin)
                {
                    Admin.QueueDelete(Queue);
                    Admin.QueueDelete(DeadQueue);
                    Admin.ExchangeDelete(Queue + ".exchange");
                    Admin.ExchangeDelete(Queue + ".dlx");
                }
            }
        }
    }

    private sealed class State
    {
        public readonly ConcurrentBag<Guid> Local = [];
        public readonly ConcurrentBag<Guid> Handled = [];
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Good : IntegrationEvent;
    private sealed class Bad : IntegrationEvent;
    private sealed class Unknown : IntegrationEvent;
    private sealed class Slow : IntegrationEvent;

    private sealed class LocalHandler(State state) : IIntegrationEventHandler<IntegrationEvent>
    {
        public Task Handle(IntegrationEvent message, CancellationToken cancellationToken)
        {
            state.Local.Add(message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class BusyResource
    {
        public bool Busy { get; set; }
    }

    private sealed class First(BusyResource resource) : IIntegrationEventHandler<Good>
    {
        public async Task Handle(Good message, CancellationToken cancellationToken)
        {
            resource.Busy = true;
            await Task.Delay(10, cancellationToken);
            resource.Busy = false;
        }
    }

    private sealed class Last(BusyResource resource, State state) : IIntegrationEventHandler<Good>
    {
        public Task Handle(Good message, CancellationToken cancellationToken)
        {
            Assert.False(resource.Busy);
            state.Handled.Add(message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class Failing : IIntegrationEventHandler<Bad>
    {
        public Task Handle(Bad message, CancellationToken cancellationToken) => throw new InvalidOperationException();
    }

    private sealed class LastBad(State state) : IIntegrationEventHandler<Bad>
    {
        public Task Handle(Bad message, CancellationToken cancellationToken)
        {
            state.Handled.Add(message.Id);
            return Task.CompletedTask;
        }
    }

    private sealed class Blocking(State state) : IIntegrationEventHandler<Slow>
    {
        public async Task Handle(Slow message, CancellationToken cancellationToken)
        {
            state.Started.TrySetResult();
            await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
        }
    }
}
