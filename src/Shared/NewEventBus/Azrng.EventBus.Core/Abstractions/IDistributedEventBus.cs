namespace Azrng.EventBus.Core.Abstractions;

/// <summary>通过消息中间件发布事件，发布完成不代表订阅方已处理。</summary>
public interface IDistributedEventBus : IEventBus;
