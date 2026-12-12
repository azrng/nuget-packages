# Azrng.EventBus.Core

提供 .NET 8、9、10 的事件契约、处理器接口和订阅扩展。可以在多个项目共用的契约库中单独安装 Core。运行时选择 [InMemory](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.InMemory/README.md) 或 [RabbitMQ](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.RabbitMQ/README.md)，实现包会自动引用 Core。

```shell
dotnet add package Azrng.EventBus.Core --version 2.0.0
```

## 定义事件和处理器

事件继承 `IntegrationEvent`，创建时自动生成 `Guid Id` 和 UTC 时间 `CreationDate`。建议使用只读属性，避免并行处理时相互修改。

```csharp
using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;

public sealed class OrderCreated : IntegrationEvent
{
    public int OrderId { get; init; }
}

public sealed class OrderCreatedHandler : IIntegrationEventHandler<OrderCreated>
{
    public Task Handle(OrderCreated message, CancellationToken cancellationToken)
    {
        Console.WriteLine($"收到订单 {message.OrderId}，事件 {message.Id}");
        return Task.CompletedTask;
    }
}
```

## 注册和发布

例如在安装 InMemory 的宿主中注册处理器。

```csharp
builder.Services.AddInMemoryEventBus()
    .AddSubscription<OrderCreated, OrderCreatedHandler>();
```

也可以在总线构建器上调用 `.AddAutoSubscription(typeof(OrderCreatedHandler).Assembly)`。扫描会注册每个具体类实现的全部闭合事件接口，相同事件和处理器的组合在每个总线上只注册一次。裁剪或 Native AOT 项目请使用显式订阅，反射扫描可能遗漏处理器。

```csharp
public sealed class OrderService(IEventBus bus)
{
    public Task NotifyAsync(int orderId, CancellationToken ct) =>
        bus.PublishAsync(new OrderCreated { OrderId = orderId }, ct);
}
```

| 使用场景 | 注入接口 | 等待发布完成的含义 |
| --- | --- | --- |
| 进程内 | `ILocalEventBus` | 本地处理器已结束，失败按配置处理 |
| 跨项目 | `IDistributedEventBus` | RabbitMQ 已确认且消息未被退回，订阅方可能还在处理 |
| 只注册一种总线 | 也可注入 `IEventBus` | 与对应专用接口相同 |

同时注册 InMemory 和 RabbitMQ 时，解析 `IEventBus` 会抛出 `InvalidOperationException`。同一业务类可以同时注入两个专用接口。各自的订阅、处理器与 JSON 配置独立。

## 自定义实现

实现 `IEventBus.PublishAsync`，通过依赖注入扩展返回 `IEventBusBuilder`，即可复用订阅扩展。可选的 `EventBusBase` 提供日志、订阅信息、字符串和 UTF-8 字节序列化方法。

- 构建器的 `IsLocal` 默认为 `false`。使用默认 `EventBusSubscriptionInfo.EventTypes` 将消息名映射到类型，并按事件类型解析带键的 `IIntegrationEventHandler`。不同类型的短名冲突会在解析选项时抛出异常。
- `IsLocal` 为 `true` 时，使用名为 `nameof(ILocalEventBus)` 的订阅选项。调用 `GetLocalHandlers(eventType)` 获取处理器类型，按处理器自身类型和 `typeof(ILocalEventBus)` 服务键分别解析。
- `ConfigureJsonOptions` 仅配置当前总线的 JSON 选项。InMemory 直接传递原对象，无需配置序列化。

## 2.0.0 变更

新增本地与分布式发布接口，隔离两种订阅。自动扫描支持多事件处理器并消除重复注册，裁剪时提示显式订阅。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.Core/CHANGELOG.md) · [GitHub 仓库](https://github.com/azrng/nuget-packages)

版权归 Azrng 所有
