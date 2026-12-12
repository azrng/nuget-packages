namespace Azrng.EventBus.InMemory;

/// <summary>
/// InMemory 事件总线配置选项
/// </summary>
public class InMemoryEventBusOptions
{
    /// <summary>
    /// 处理器失败策略，默认 LogAndContinue。调用方取消始终传播，非法枚举值在选项校验时被拒绝。
    /// </summary>
    public HandlerFailurePolicy HandlerFailurePolicy { get; set; } = HandlerFailurePolicy.LogAndContinue;
}
