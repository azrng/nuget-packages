using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;

namespace Azrng.EventBus.RabbitMQ.Test;

public class RabbitMQEventBusTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DualBusShouldRequireExplicitSelectionAndKeepPublisherOnlyQueueOptional(bool localFirst)
    {
        var services = new ServiceCollection();
        void RegisterLocal() => services.AddInMemoryEventBus()
            .ConfigureJsonOptions(options => options.WriteIndented = true)
            .AddSubscription<IntegrationEvent, Handler>();

        if (localFirst)
        {
            RegisterLocal();
        }

        services.AddRabbitMqEventBus(o => o.SubscriptionClientName = string.Empty);
        if (!localFirst)
        {
            RegisterLocal();
        }

        using var provider = services.BuildServiceProvider(true);
        var error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IEventBus>());
        Assert.Contains(nameof(ILocalEventBus), error.Message);
        Assert.Contains(nameof(IDistributedEventBus), error.Message);
        Assert.NotNull(provider.GetRequiredService<ILocalEventBus>());
        Assert.Same(provider.GetRequiredService<IHostedService>(), provider.GetRequiredService<IDistributedEventBus>());
        var remote = provider.GetRequiredService<IOptions<EventBusSubscriptionInfo>>().Value;
        Assert.Empty(remote.EventTypes);
        Assert.False(remote.JsonSerializerOptions.WriteIndented);
        Assert.Empty(provider.GetKeyedServices<IIntegrationEventHandler>(typeof(IntegrationEvent)));
    }

    [Theory]
    [InlineData("", 1, 1)]
    [InlineData("test", -1, 1)]
    [InlineData("test", 1, 0)]
    public void RejectsInvalidOptions(string queue, int retry, ushort prefetch)
    {
        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(o =>
        {
            o.SubscriptionClientName = queue;
            o.RetryCount = retry;
            o.PrefetchCount = prefetch;
        }).AddSubscription<IntegrationEvent, Handler>();
        using var provider = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value);
    }

    [Fact]
    public void ConfigurationSectionBindsAndScopesDeadLetters()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RabbitMQ:SubscriptionClientName"] = "orders",
            ["RabbitMQ:Port"] = "5678",
            ["RabbitMQ:DeadLetterQueueName"] = "custom"
        }).Build();
        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(config.GetRequiredSection("RabbitMQ")).AddSubscription<IntegrationEvent, Handler>();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value;
        Assert.Equal("orders.dlx", options.DeadLetterExchangeName);
        Assert.Equal("custom", options.DeadLetterQueueName);
        Assert.Equal(5678, options.Port);
        Assert.Equal(5678, Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>()).Port);
        Assert.NotNull(provider.GetRequiredService<IEventBus>());
    }

    [Fact]
    public void ConnectionStringFromSectionOverridesOnlyConnectionFields()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RabbitMQ:ConnectionString"] = "amqp://orders:p%40ss@mq.example.com:5678/%2Forders",
            ["RabbitMQ:HostName"] = "",
            ["RabbitMQ:Port"] = "0",
            ["RabbitMQ:SubscriptionClientName"] = "inventory",
            ["RabbitMQ:ExchangeName"] = "events"
        }).Build();
        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(config.GetRequiredSection("RabbitMQ")).AddSubscription<IntegrationEvent, Handler>();
        using var provider = services.BuildServiceProvider();
        var factory = Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>());
        Assert.Equal("mq.example.com", factory.HostName);
        Assert.Equal(5678, factory.Port);
        Assert.Equal("/orders", factory.VirtualHost);
        Assert.Equal("orders", factory.UserName);
        Assert.Equal("p@ss", factory.Password);
        Assert.True(factory.DispatchConsumersAsync);
        Assert.False(factory.AutomaticRecoveryEnabled);
        var options = provider.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value;
        Assert.Equal("inventory.dlq", options.DeadLetterQueueName);
        Assert.Equal("events", options.ExchangeName);
    }

    [Fact]
    public void ConnectionStringFromDelegateSupportsAmqps()
    {
        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(o => o.ConnectionString = "amqps://mq.example.com/%2F");
        using var provider = services.BuildServiceProvider();
        var factory = Assert.IsType<ConnectionFactory>(provider.GetRequiredService<IConnectionFactory>());
        Assert.True(factory.Ssl.Enabled);
        Assert.Equal(5671, factory.Port);
        Assert.Equal("/", factory.VirtualHost);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("mq.example.com")]
    [InlineData("http://mq.example.com")]
    [InlineData("amqp:///")]
    [InlineData("amqp://mq.example.com:0")]
    [InlineData("amqp://user:secret@mq.example.com/a/b")]
    public void RejectsInvalidConnectionStringWithoutExposingCredentials(string value)
    {
        var services = new ServiceCollection();
        services.AddRabbitMqEventBus(o => o.ConnectionString = value);
        using var provider = services.BuildServiceProvider();
        var error = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value);
        Assert.Contains("ConnectionString", error.Message);
        Assert.DoesNotContain("secret", error.ToString());
    }

    [Fact]
    public async Task PublisherOnlyWaitsForAckAndRecoversFromModelShutdown()
    {
        var factory = new Mock<IConnectionFactory>();
        var connection = new Mock<IConnection>();
        var topology = new Mock<IModel>();
        var publisher = new Mock<IModel>();
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.SetupGet(c => c.IsOpen).Returns(true);
        connection.SetupSequence(c => c.CreateModel())
            .Returns(topology.Object).Returns(publisher.Object).Returns(new Mock<IModel>().Object);
        var attempts = 0;
        factory.Setup(f => f.CreateConnection()).Returns(() =>
        {
            if (Interlocked.Increment(ref attempts) == 2)
            {
                second.TrySetResult();
            }
            return connection.Object;
        });
        publisher.Setup(m => m.CreateBasicProperties()).Returns(Mock.Of<IBasicProperties>());
        publisher.Setup(m => m.BasicPublish("direct_exchange", "IntegrationEvent", true,
            It.IsAny<IBasicProperties>(), It.IsAny<ReadOnlyMemory<byte>>())).Callback(() => sent.TrySetResult());
        var services = new ServiceCollection();
        services.AddSingleton(factory.Object);
        services.AddRabbitMqEventBus(o => o.RetryCount = 0);
        await using var provider = services.BuildServiceProvider();
        var host = provider.GetRequiredService<IHostedService>();
        await host.StartAsync(default);
        var pending = provider.GetRequiredService<IEventBus>().PublishAsync(new IntegrationEvent());
        await sent.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(pending.IsCompleted);
        publisher.Raise(m => m.BasicAcks += null, new BasicAckEventArgs { DeliveryTag = 1 });
        await pending.WaitAsync(TimeSpan.FromSeconds(3));
        publisher.Verify(m => m.ConfirmSelect(), Times.Once);
        topology.Verify(m => m.ExchangeDeclare("direct_exchange", "direct", true, false, null), Times.Once);
        topology.Verify(m => m.QueueDeclare(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>(),
            It.IsAny<bool>(), It.IsAny<IDictionary<string, object>>()), Times.Never);
        topology.Raise(m => m.ModelShutdown += null, new ShutdownEventArgs(ShutdownInitiator.Peer, 406, "测试关闭"));
        await second.Task.WaitAsync(TimeSpan.FromSeconds(4));
        await host.StopAsync(default);
    }

    [Fact]
    public async Task ZeroRetriesAndDisposalBeforeStartAreSupported()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRabbitMqEventBus(o =>
        {
            o.SubscriptionClientName = "test";
            o.RetryCount = 0;
        });
        await using var provider = services.BuildServiceProvider();
        var host = provider.GetRequiredService<IHostedService>();
        var bus = provider.GetRequiredService<IEventBus>();
        Assert.Same(host, bus);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            bus.PublishAsync(new IntegrationEvent(), new CancellationToken(true)));
        await host.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(2));
    }

    private sealed class Handler : IIntegrationEventHandler<IntegrationEvent>
    {
        public Task Handle(IntegrationEvent message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
