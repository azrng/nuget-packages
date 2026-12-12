using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class EventBusBuilderExtensions
{
    /// <summary>配置当前总线的 JSON 序列化选项。本地事件直接传递原对象。</summary>
    public static IEventBusBuilder ConfigureJsonOptions(this IEventBusBuilder eventBusBuilder,
                                                        Action<JsonSerializerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var name = eventBusBuilder.IsLocal ? nameof(ILocalEventBus) : string.Empty;
        eventBusBuilder.Services.Configure<EventBusSubscriptionInfo>(name, o => configure(o.JsonSerializerOptions));
        return eventBusBuilder;
    }

    /// <summary>显式订阅事件。相同总线上的同一事件和处理器组合只注册一次。</summary>
    public static IEventBusBuilder AddSubscription<T, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
        Th>(this IEventBusBuilder eventBusBuilder)
        where T : IntegrationEvent
        where Th : class, IIntegrationEventHandler<T>
    {
        RegisterHandler(eventBusBuilder, typeof(T), typeof(Th));
        return eventBusBuilder;
    }

    /// <summary>扫描指定程序集，注册每个具体处理器实现的全部事件接口。裁剪或 Native AOT 请使用显式订阅。</summary>
    [RequiresUnreferencedCode("程序集扫描可能遗漏被裁剪的处理器，请改用 AddSubscription 显式订阅。")]
    public static IEventBusBuilder AddAutoSubscription(this IEventBusBuilder eventBusBuilder, params Assembly[] assemblies)
    {
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var handlerType in assembly.GetTypes())
            {
                if (!handlerType.IsClass || handlerType.IsAbstract || handlerType.ContainsGenericParameters ||
                    !typeof(IIntegrationEventHandler).IsAssignableFrom(handlerType))
                {
                    continue;
                }

                foreach (var contract in handlerType.GetInterfaces())
                {
                    if (contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>))
                    {
                        RegisterHandler(eventBusBuilder, contract.GenericTypeArguments[0], handlerType);
                    }
                }
            }
        }

        return eventBusBuilder;
    }

    private static void RegisterHandler(IEventBusBuilder builder, Type eventType,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type handlerType)
    {
        var services = builder.Services;
        if (builder.IsLocal)
        {
            // 按处理器类型逐个解析，避免一次构造整组处理器导致失败相互影响。
            services.TryAddKeyedTransient(handlerType, typeof(ILocalEventBus), handlerType);
            services.Configure<EventBusSubscriptionInfo>(nameof(ILocalEventBus),
                info => info.AddLocalHandler(eventType, handlerType));
            return;
        }

        services.TryAddEnumerable(ServiceDescriptor.KeyedTransient(typeof(IIntegrationEventHandler), eventType, handlerType));
        services.Configure<EventBusSubscriptionInfo>(info =>
        {
            // 分布式消息的路由键只有类型短名，不能让不同的类型覆盖同一个名称。
            if (info.EventTypes.TryGetValue(eventType.Name, out var existing) && existing != eventType)
            {
                throw new InvalidOperationException(
                    $"事件类型名 \"{eventType.Name}\" 已被 {existing.FullName} 注册，{eventType.FullName} 与之同名，" +
                    "消息路由按类型名（不含命名空间）匹配，请重命名其中一个事件类");
            }

            info.EventTypes[eventType.Name] = eventType;
        });
    }
}
