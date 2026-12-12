using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EventBus.Core.Abstractions;

/// <summary>
/// 事件总线构建者
/// </summary>
public interface IEventBusBuilder
{
    IServiceCollection Services { get; }

    /// <summary>本地总线按运行时类型独立订阅，其他总线默认按消息名称路由。</summary>
    bool IsLocal => false;
}
