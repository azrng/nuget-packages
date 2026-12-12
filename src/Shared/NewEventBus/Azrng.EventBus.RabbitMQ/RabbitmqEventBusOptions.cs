namespace Azrng.EventBus.RabbitMQ;

/// <summary>
/// RabbitMQ 事件总线配置选项
/// </summary>
public class RabbitmqEventBusOptions
{
    /// <summary>
    /// AMQP 或 AMQPS 连接 URI。默认未设置，使用分项配置。
    /// 设置后覆盖 HostName、Port、VirtualHost、UserName 和 Password，格式错误时启动校验失败。
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// host 地址
    /// </summary>
    public string HostName { get; set; } = "localhost";

    /// <summary>
    /// 虚拟 host
    /// </summary>
    public string VirtualHost { get; set; } = "/";

    /// <summary>
    /// 用户名
    /// </summary>
    public string UserName { get; set; } = "guest";

    /// <summary>
    /// 密码
    /// </summary>
    public string Password { get; set; } = "guest";

    /// <summary>
    /// 端口
    /// </summary>
    public int Port { get; set; } = 5672;

    /// <summary>
    /// 消费队列名。订阅事件时必填，不同服务使用不同名称，纯发布方可省略。
    /// </summary>
    public string SubscriptionClientName { get; set; } = string.Empty;

    /// <summary>
    /// 发布遇到临时故障后的重试次数，默认 10 次，0 表示不重试。未路由时不重试。
    /// </summary>
    public int RetryCount { get; set; } = 10;

    /// <summary>
    /// 每个消费者允许的未确认消息数，默认 1，必须大于 0。
    /// </summary>
    public ushort PrefetchCount { get; set; } = 1;

    /// <summary>
    /// 交换机名称（事件发布到该交换机）
    /// </summary>
    public string ExchangeName { get; set; } = "direct_exchange";

    /// <summary>
    /// 死信交换机名称，默认使用消费队列名加 .dlx。
    /// </summary>
    public string DeadLetterExchangeName
    {
        get => _deadLetterExchangeName ?? $"{SubscriptionClientName}.dlx";
        set => _deadLetterExchangeName = value;
    }

    private string? _deadLetterExchangeName;

    /// <summary>
    /// 死信队列名称，默认使用消费队列名加 .dlq。
    /// </summary>
    public string DeadLetterQueueName
    {
        get => _deadLetterQueueName ?? $"{SubscriptionClientName}.dlq";
        set => _deadLetterQueueName = value;
    }

    private string? _deadLetterQueueName;
}
