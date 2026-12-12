using System.Text.Json;

namespace Azrng.EventBus.Core.Abstractions;

/// <summary>
/// 事件总线订阅信息类
/// </summary>
public class EventBusSubscriptionInfo
{
    private readonly Dictionary<Type, List<Type>> _localHandlers = [];

    /// <summary>按事件的实际类型获取本地处理器类型，未订阅时返回空集合。</summary>
    public IReadOnlyList<Type> GetLocalHandlers(Type eventType) =>
        _localHandlers.TryGetValue(eventType, out var handlers) ? handlers : Array.Empty<Type>();

    internal void AddLocalHandler(Type eventType, Type handlerType)
    {
        if (!_localHandlers.TryGetValue(eventType, out var handlers))
        {
            handlers = [];
            _localHandlers.Add(eventType, handlers);
        }

        if (!handlers.Contains(handlerType))
        {
            handlers.Add(handlerType);
        }
    }

    /// <summary>
    /// 事件类型存储  key：类型名 value：类型值
    /// </summary>
    public Dictionary<string, Type> EventTypes { get; } = [];

    /// <summary>
    /// 序列化配置
    /// </summary>
    public JsonSerializerOptions JsonSerializerOptions { get; } = new();
}
