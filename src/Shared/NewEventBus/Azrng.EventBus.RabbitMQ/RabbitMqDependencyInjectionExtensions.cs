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
            .Validate(o => o.ConnectionString is null || IsValidConnectionString(o.ConnectionString),
                "ConnectionString 必须是包含主机名的 amqp:// 或 amqps:// URI，请检查端口和虚拟主机编码")
            .Validate(o => o.ConnectionString is not null || (!string.IsNullOrWhiteSpace(o.HostName) && o.Port is > 0 and <= 65535),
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

        // 断线恢复由事件总线统一负责，避免客户端自动重放与总线重建消费者叠加。
        services.TryAddSingleton<IConnectionFactory>(sp =>
        {
            var config = sp.GetRequiredService<IOptions<RabbitmqEventBusOptions>>().Value;
            var factory = new ConnectionFactory
            {
                DispatchConsumersAsync = true,
                AutomaticRecoveryEnabled = false
            };
            if (config.ConnectionString is not null)
            {
                factory.Uri = new Uri(config.ConnectionString);
            }
            else
            {
                factory.HostName = config.HostName;
                factory.VirtualHost = config.VirtualHost;
                factory.UserName = config.UserName;
                factory.Password = config.Password;
                factory.Port = config.Port;
            }

            return factory;
        });
        services.TryAddSingleton<IConnection>(sp =>
            sp.GetRequiredService<IConnectionFactory>().CreateConnection());

        services.TryAddSingleton<RabbitMQEventBus>();
        services.TryAddSingleton<IDistributedEventBus>(sp => sp.GetRequiredService<RabbitMQEventBus>());
        services.TryAddSingleton<IEventBus>(sp =>
            sp.GetRequiredService<IServiceProviderIsService>().IsService(typeof(ILocalEventBus))
                ? throw new InvalidOperationException("已注册两种事件总线，请明确注入 ILocalEventBus 或 IDistributedEventBus。")
                : sp.GetRequiredService<IDistributedEventBus>());
        services.AddHostedService(sp => sp.GetRequiredService<RabbitMQEventBus>());

        return new EventBusBuilder(services);
    }

    private static bool IsValidConnectionString(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("amqp" or "amqps") ||
            uri.Host.Length == 0 || uri.Port == 0 || uri.Fragment.Length > 0 || !uri.IsWellFormedOriginalString())
        {
            return false;
        }

        // 让客户端校验用户名、密码和虚拟主机的编码，不把可能含凭据的原始异常带到启动日志。
        try
        {
            _ = new ConnectionFactory { Uri = uri };
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return false;
        }
    }

    private class EventBusBuilder(IServiceCollection services) : IEventBusBuilder
    {
        public IServiceCollection Services => services;
    }
}
