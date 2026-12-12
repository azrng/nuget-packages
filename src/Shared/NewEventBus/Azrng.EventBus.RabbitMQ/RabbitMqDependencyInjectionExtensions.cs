using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.RabbitMQ;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>注册 RabbitMQ 事件总线和后台连接服务。</summary>
public static class RabbitMqDependencyInjectionExtensions
{
    /// <summary>
    /// 从配置节读取 RabbitMQ 选项。未注册订阅时仅声明业务交换机。
    /// </summary>
    public static IEventBusBuilder AddRabbitMqEventBus(this IServiceCollection services, IConfigurationSection section)
    {
        ArgumentNullException.ThrowIfNull(section);
        return services.AddRabbitMqEventBus(options => section.Bind(options));
    }

    /// <summary>
    /// 注册 RabbitMQ 事件总线。可链式注册订阅，订阅时必须指定消费队列名。
    /// </summary>
    public static IEventBusBuilder AddRabbitMqEventBus(this IServiceCollection services,
                                                       Action<RabbitmqEventBusOptions> action)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(action);

        services.AddLogging();
        services.AddOptions<RabbitmqEventBusOptions>()
            .Configure(action)
            .Validate(o => !string.IsNullOrWhiteSpace(o.HostName) && o.Port is > 0 and <= 65535,
                "HostName 不能为空，Port 必须在 1 到 65535 之间")
            .Validate(o => o.RetryCount >= 0 && o.PrefetchCount > 0, "RetryCount 不能为负数，PrefetchCount 必须大于 0")
            .Validate(o => !string.IsNullOrWhiteSpace(o.ExchangeName), "ExchangeName 不能为空")
            .Validate<IOptions<EventBusSubscriptionInfo>>((o, subscriptions) =>
                subscriptions.Value.EventTypes.Count == 0 || !string.IsNullOrWhiteSpace(o.SubscriptionClientName),
                "订阅事件时必须设置 SubscriptionClientName")
            .Validate<IOptions<EventBusSubscriptionInfo>>((o, subscriptions) =>
                subscriptions.Value.EventTypes.Count == 0 ||
                (!string.IsNullOrWhiteSpace(o.DeadLetterExchangeName) && o.DeadLetterExchangeName != o.ExchangeName &&
                 !string.IsNullOrWhiteSpace(o.DeadLetterQueueName) && o.DeadLetterQueueName != o.SubscriptionClientName),
                "死信交换机和死信队列名称不能为空，且不能与对应业务资源同名")
            .ValidateOnStart();

        // IConnection 注册保留兼容（供用户直接注入）；事件总线自身通过工厂在每次重连时新建连接。
        // 不启用 AutomaticRecoveryEnabled：断线恢复由 RabbitMQEventBus 消费循环统一负责，
        // 避免客户端自动重放消费者与总线重建消费 channel 叠加造成重复消费
        services.TryAddSingleton<IConnectionFactory>(sp =>
        {
            var config = sp.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value;
            return new ConnectionFactory
                   {
                       HostName = config.HostName,
                       DispatchConsumersAsync = true,
                       VirtualHost = config.VirtualHost,
                       UserName = config.UserName,
                       Password = config.Password,
                       Port = config.Port,
                       AutomaticRecoveryEnabled = false
                   };
        });
        services.TryAddSingleton<IConnection>(sp =>
            sp.GetRequiredService<IConnectionFactory>().CreateConnection());

        services.TryAddSingleton<RabbitMQEventBus>();
        services.TryAddSingleton<IEventBus>(sp => sp.GetRequiredService<RabbitMQEventBus>());
        services.AddHostedService(sp => sp.GetRequiredService<RabbitMQEventBus>());

        return new EventBusBuilder(services);
    }

    private class EventBusBuilder(IServiceCollection services) : IEventBusBuilder
    {
        public IServiceCollection Services => services;
    }
}
