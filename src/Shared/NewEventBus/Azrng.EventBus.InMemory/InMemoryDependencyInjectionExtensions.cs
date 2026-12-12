using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.InMemory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class InMemoryDependencyInjectionExtensions
{
    /// <summary>
    /// 添加 InMemory 的事件总线（默认选项）。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <returns>事件总线构建者。</returns>
    public static IEventBusBuilder AddInMemoryEventBus(this IServiceCollection services)
    {
        return services.AddInMemoryEventBus(_ => { });
    }

    /// <summary>
    /// 添加 InMemory 的事件总线。
    /// </summary>
    /// <param name="services">服务集合。</param>
    /// <param name="configure">选项配置。</param>
    /// <returns>事件总线构建者。</returns>
    public static IEventBusBuilder AddInMemoryEventBus(this IServiceCollection services,
                                                       Action<InMemoryEventBusOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddLogging();
        services.AddOptions<InMemoryEventBusOptions>()
            .Configure(configure)
            .Validate(o => Enum.IsDefined(o.HandlerFailurePolicy), "HandlerFailurePolicy 只能为 LogAndContinue 或 Throw")
            .ValidateOnStart();
        services.TryAddSingleton<ILocalEventBus>(sp =>
        {
            var subscriptions = sp.GetRequiredService<IOptionsFactory<EventBusSubscriptionInfo>>()
                .Create(nameof(ILocalEventBus));
            return new InMemoryEventBus(sp.GetRequiredService<ILogger<InMemoryEventBus>>(), sp,
                OptionsFactory.Create(subscriptions), sp.GetRequiredService<IOptions<InMemoryEventBusOptions>>());
        });
        services.TryAddSingleton<IEventBus>(sp =>
            sp.GetRequiredService<IServiceProviderIsService>().IsService(typeof(IDistributedEventBus))
                ? throw new InvalidOperationException("已注册两种事件总线，请明确注入 ILocalEventBus 或 IDistributedEventBus。")
                : sp.GetRequiredService<ILocalEventBus>());

        return new EventBusBuilder(services);
    }

    private class EventBusBuilder(IServiceCollection services) : IEventBusBuilder
    {
        public IServiceCollection Services => services;
        public bool IsLocal => true;
    }
}
