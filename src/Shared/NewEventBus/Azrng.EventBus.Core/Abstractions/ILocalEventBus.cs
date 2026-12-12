namespace Azrng.EventBus.Core.Abstractions;

/// <summary>在当前进程中分发事件，等待本地处理器完成。</summary>
public interface ILocalEventBus : IEventBus;
