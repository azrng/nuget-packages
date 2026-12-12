namespace Azrng.EventBus.InMemory;

/// <summary>
/// 处理器失败策略
/// </summary>
public enum HandlerFailurePolicy
{
    /// <summary>
    /// 处理器构造、执行或释放失败时记录错误日志并继续（默认）。调用方取消仍会传播。
    /// </summary>
    LogAndContinue = 0,

    /// <summary>
    /// 等全部处理器执行完毕后，向发布方抛出 AggregateException（单个失败仍不阻断其他处理器）
    /// </summary>
    Throw = 1
}
