# Azrng.EventBus.RabbitMQ 变更记录

## 2.0.0

- 配合 Core 2.0.0 提供 `IDistributedEventBus`，与 InMemory 的订阅隔离。双总线时解析 `IEventBus` 会明确报错。
- 配置节和委托均可直接设置 ConnectionString，支持 AMQP 和 AMQPS URI，启动时校验格式。
- 发布串行复用通道，等待代理确认。未路由会抛出异常，取消或超时后丢弃未完成确认的通道。
- 业务交换机和死信交换机均持久化。消费通道关闭或消费者被取消时也会重建连接和拓扑。
- 支持配置节注册。无订阅时不创建消费资源。默认死信资源名从消费队列名派生，可单独覆盖。
- 增加 PrefetchCount，支持 RetryCount 为 0。限制发布退避和等待时间。
- 同一消息的处理器串行执行，停机时未确认消息可重新投递，重复释放安全。

## 1.2.0

- 消费失败的消息转入死信队列（原实现无条件 ACK 会丢消息）
- 发布复用单一 channel，修复每次发布新建 channel 的泄漏
- broker 不可用时消费端指数退避自动重连（原实现只尝试一次，失败后消费端永久失效）
- 发布重试管道覆盖 channel 级异常（AlreadyClosedException / OperationInterruptedException）
- 处理器收到 CancellationToken；应用停机时优雅退出消费循环
- 启动期配置校验：SubscriptionClientName 必填
- 处理 mandatory 消息的 BasicReturn，未路由消息记录 Warning 而非静默丢弃
- 未声明 AOT 兼容（RabbitMQ.Client 6.x 限制），并补 Nullable 支持

## 1.1.0

- 支持.Net10并优化

## 1.0.0

- 初始版本
