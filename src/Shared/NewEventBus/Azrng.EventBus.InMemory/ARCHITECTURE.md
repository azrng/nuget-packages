# Azrng.EventBus.InMemory 2.0.0 工作原理

## 分发边界

`PublishAsync` 在调用链内完成分发，只有调用方等待它才能观察完成、取消和失败。没有后台消息队列、持久化、重试或跨进程投递。不保证多个处理器的执行顺序。涉及强一致性的业务操作应自行设置事务边界。

## 注册与选择

`AddInMemoryEventBus` 注册日志、失败策略校验和单例 `ILocalEventBus`。`AddRabbitMqEventBus` 注册 `IDistributedEventBus`。两者都仅尝试注册一次默认的 `IEventBus`。解析默认接口时检查容器中是否存在另一种总线，避免注册顺序影响发布目的地。

| 注册方式 | 解析 IEventBus | 专用接口 |
| --- | --- | --- |
| 仅 InMemory | 本地单例 | ILocalEventBus |
| 仅 RabbitMQ | RabbitMQ 宿主单例 | IDistributedEventBus |
| 同时注册 | 抛出 InvalidOperationException | 按目标注入对应接口 |

## 订阅隔离

Core 统一处理显式注册和扫描。扫描遍历每个具体处理器实现的所有闭合事件接口。反射无法保证类型在裁剪后仍然存在，所以裁剪和 Native AOT 项目使用显式注册。

- InMemory 的构建器标记 `IsLocal`。订阅信息使用 `nameof(ILocalEventBus)` 具名选项。按事件的运行时类型保存处理器类型列表，重复组合只登记一次。处理器以自身类型和 `typeof(ILocalEventBus)` 服务键注册为瞬态服务。
- RabbitMQ 使用默认选项，以事件类名作为消息路由键，以实际事件类型为键解析处理器。仅 RabbitMQ 的订阅会参与队列名校验、交换机绑定和消费。
- 同一事件可以同时订阅到两个总线。分别扫描同一程序集也会分别注册，不会自动判断某个处理器属于哪个总线。混合项目建议显式订阅或按程序集划分处理器。

## 发布与释放

1. 校验事件和取消令牌。按实际类型查找订阅，未命中时记录警告并返回。相同短名、不同命名空间的类型不会误投。
2. 单个处理器直接等待。多个处理器分别启动异步操作，再通过 `Task.WhenAll` 等待所有操作结束。同步代码不会被强制调度到线程池。
3. 每次调用独立创建异步作用域，在其中解析一个处理器、调用 `Handle`、释放作用域。一个构造函数失败不会阻断其他处理器。Scoped 依赖相互隔离，单例依赖和原事件对象仍然共享。
4. 构造、执行、释放失败时记录日志。默认策略不保留异常，`Throw` 策略只在有失败时构造 `AggregateException`。已完成的业务操作不会回滚。
5. 调用方取消优先于失败汇总。等待已启动的调用和释放结束后返回取消状态。处理器自己抛出的取消异常在调用方未取消时仍按普通失败处理。忽略令牌的处理器可能延迟取消完成。

## 回归验证

- `Azrng.EventBus.InMemory.Test` 验证分发、并发作用域、取消、失败隔离、参数校验和同名事件。
- `Azrng.EventBus.Core.Test` 验证多接口扫描、去重和分布式同名冲突。
- `Azrng.EventBus.RabbitMQ.Test` 验证两种注册顺序，以及真实代理下相同事件的独立发布与消费。运行集成测试时使用独立实例，通过 `AZRNG_RABBITMQ_TEST_URI` 提供 AMQP 连接地址。
