# Azrng.EventBus.InMemory

在 .NET 8、9、10 的同一进程内发布和订阅事件。无需消息服务、连接字符串或后台线程。适合清理本地缓存、刷新视图等需要等待处理完成的操作。事件不会持久化，也不会跨进程投递。

```shell
dotnet add package Azrng.EventBus.InMemory --version 2.0.0
```

## 两步跑通发布和订阅

在控制台项目的 `Program.cs` 中注册处理器，再发布一条事件。运行后输出「订单 111 已创建」。

```csharp
using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddInMemoryEventBus()
    .AddSubscription<OrderCreated, OrderCreatedHandler>();

await using var provider = services.BuildServiceProvider();
var bus = provider.GetRequiredService<IEventBus>();
await bus.PublishAsync(new OrderCreated { OrderId = 111 });

public sealed class OrderCreated : IntegrationEvent
{
    public int OrderId { get; init; }
}

public sealed class OrderCreatedHandler : IIntegrationEventHandler<OrderCreated>
{
    public Task Handle(OrderCreated message, CancellationToken cancellationToken)
    {
        Console.WriteLine($"订单 {message.OrderId} 已创建");
        return Task.CompletedTask;
    }
}
```

在 ASP.NET Core 中直接使用 `builder.Services`，由宿主创建服务容器。业务类可通过构造函数注入 `IEventBus` 或 `ILocalEventBus`，两个接口指向同一实例。注册时已补齐日志服务。

## 自动订阅与失败策略

处理器较多时，可将上面的注册替换为程序集扫描。以下示例同时开启失败上报。

```csharp
using Azrng.EventBus.InMemory;

builder.Services.AddInMemoryEventBus(options =>
{
    options.HandlerFailurePolicy = HandlerFailurePolicy.Throw;
}).AddAutoSubscription(typeof(OrderCreatedHandler).Assembly);
```

扫描会注册具体处理器实现的所有事件接口，跳过抽象类和开放泛型。同一总线重复注册相同的事件和处理器只执行一次。**裁剪或 Native AOT 请使用第一段示例中的显式订阅**，反射扫描可能遗漏已被裁剪的处理器。

| 情况 | 发布方观察到的行为 |
| --- | --- |
| 无匹配订阅 | 记录警告并返回 |
| 默认 `LogAndContinue` | 处理器构造、执行或释放失败时记录错误，其他处理器继续 |
| `Throw` | 等待所有处理器结束后抛出 `AggregateException`，可查看 `InnerExceptions` |
| 调用方取消 | 发布前已取消则直接退出。执行中取消会等待已启动的处理器退出，再传播 `OperationCanceledException` |

多个处理器并行执行，各自拥有独立的异步作用域。它们不会共享 Scoped 服务或发布方的请求作用域。处理器收到的是同一个事件对象，建议使用只读属性，并将取消令牌传给下游操作。

## 同一个项目同时使用 RabbitMQ

另外安装 `Azrng.EventBus.RabbitMQ` 2.0.0。在 ASP.NET Core 的 `Program.cs` 中使用以下注册。假设其他服务已订阅订单事件，本项目用本地处理器记录订单，再将事件发布到 RabbitMQ。

```csharp
builder.Services.AddInMemoryEventBus()
    .AddSubscription<OrderCreated, OrderCreatedHandler>();

builder.Services.AddRabbitMqEventBus(options =>
{
    // 仅用于本机开发，部署时从配置中读取连接信息。
    options.ConnectionString = "amqp://guest:guest@localhost:5672/%2F";
});
```

```csharp
public sealed class OrderService(ILocalEventBus local, IDistributedEventBus distributed)
{
    public async Task NotifyAsync(int orderId, CancellationToken ct)
    {
        var message = new OrderCreated { OrderId = orderId };
        await local.PublishAsync(message, ct);
        await distributed.PublishAsync(message, ct);
    }
}
```

- 两次发布彼此独立。RabbitMQ 没有匹配队列时会抛出异常，已执行的本地操作不会回滚。
- 双总线下解析 `IEventBus` 会抛出 `InvalidOperationException`，请显式选择发布接口。
- 本地订阅不会创建 RabbitMQ 队列。要在本项目接收远程事件，请在 RabbitMQ 注册中配置 `SubscriptionClientName` 并添加订阅。两个总线若都扫描同一个程序集，会各自注册其中的所有处理器。

## 2.0.0 变更

本地分发按实际类型匹配，支持不同命名空间下的同名事件。处理器作用域相互隔离，构造失败与执行失败按统一策略处理，调用方取消正常传播。新增双总线支持并减少发布时的内存分配。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.InMemory/CHANGELOG.md) · [示例宿主](https://github.com/azrng/nuget-packages/tree/master/src/Services/NewInMemoryEventBusSample) · [RabbitMQ 接入说明](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.RabbitMQ/README.md)
