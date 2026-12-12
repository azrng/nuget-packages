# Azrng.EventBus.RabbitMQ

在 .NET 8、9、10 的 Generic Host 或 ASP.NET Core 中使用 RabbitMQ 发布和订阅集成事件。宿主管理连接、交换机、消费队列、重连及停机。使用 RabbitMQ.Client 6.5.0，未声明 Native AOT 兼容。

```shell
dotnet add package Azrng.EventBus.RabbitMQ --version 2.0.0
```

## 连接 RabbitMQ

### 使用 AMQP 连接字符串

在订阅项目的 `appsettings.json` 中配置连接和消费队列。以下示例使用本机开发账号，`%2F` 表示默认虚拟主机 `/`。

```json
{
  "RabbitMQ": {
    "ConnectionString": "amqp://guest:guest@localhost:5672/%2F",
    "SubscriptionClientName": "inventory"
  }
}
```

连接字符串格式为 `amqp://用户名:密码@主机:端口/虚拟主机`，也支持 `amqps://`。虚拟主机名为 `orders` 时路径写作 `/orders`，密码中的 `@` 写作 `%40`。部署时可通过环境变量 `RabbitMQ__ConnectionString` 提供完整 URI，避免把真实凭据写进文件。

若已有标准的 `ConnectionStrings:RabbitMQ`，可改用下面的委托注册，替换后文的配置节注册。无需手动注册连接工厂。

```csharp
builder.Services.AddRabbitMqEventBus(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("RabbitMQ")
        ?? throw new InvalidOperationException("缺少 ConnectionStrings:RabbitMQ");
    options.SubscriptionClientName = "inventory";
}).AddSubscription<OrderCreated, OrderCreatedHandler>();
```

### 在 appsettings.json 中分项配置

```json
{
  "RabbitMQ": {
    "HostName": "localhost",
    "Port": 5672,
    "VirtualHost": "/",
    "UserName": "guest",
    "Password": "guest",
    "SubscriptionClientName": "inventory"
  }
}
```

省略 `ConnectionString` 时使用分项配置。若同时提供两种配置，连接字符串优先，队列名、交换机名和重试选项仍然有效。显式填写空白或无效 URI 会在启动时校验失败。

## 跨项目发布与订阅

订单服务发布 `OrderCreated`，库存服务订阅并执行处理器。两个项目都安装本包，连接同一个 RabbitMQ 虚拟主机，并使用相同的交换机，默认是 `direct_exchange`。路由键取事件类名，建议将以下事件类型放在两边共同引用的契约项目中。契约项目只需引用 `Azrng.EventBus.Core`。

```csharp
using Azrng.EventBus.Core.Events;

namespace Contracts;

public sealed class OrderCreated : IntegrationEvent
{
    public int OrderId { get; init; }
}
```

### 库存服务订阅

使用上面的订阅配置，在库存服务的 `Program.cs` 注册处理器。示例使用 .NET Generic Host，普通控制台项目还需引用 `Microsoft.Extensions.Hosting`。可以在处理器构造函数中注入业务服务，在 `Handle` 中调用它。

首次部署时先启动库存服务，等队列和绑定创建完成后再发布。此后即使库存服务暂时离线，消息也能进入已绑定的持久化队列，等服务重启后继续处理。

```csharp
using Azrng.EventBus.Core.Abstractions;
using Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddRabbitMqEventBus(builder.Configuration.GetRequiredSection("RabbitMQ"))
    .AddSubscription<OrderCreated, OrderCreatedHandler>();
await builder.Build().RunAsync();

public sealed class OrderCreatedHandler(ILogger<OrderCreatedHandler> logger)
    : IIntegrationEventHandler<OrderCreated>
{
    public Task Handle(OrderCreated message, CancellationToken cancellationToken)
    {
        logger.LogInformation("库存服务收到订单 {OrderId}，事件 {EventId}", message.OrderId, message.Id);
        return Task.CompletedTask;
    }
}
```

处理器较多时，可以将 `.AddSubscription<...>()` 换成 `.AddAutoSubscription(typeof(OrderCreatedHandler).Assembly)`。同一事件与处理器的组合重复注册只执行一次。需要自定义 JSON 时，在构建器上调用 `.ConfigureJsonOptions(...)`。

### 订单服务只发布

订单服务的 `appsettings.json` 只需提供连接信息。没有订阅时只声明业务交换机。

```json
{
  "RabbitMQ": {
    "ConnectionString": "amqp://guest:guest@localhost:5672/%2F"
  }
}
```

在 ASP.NET Core 项目的 `Program.cs` 中注册总线并发布事件。

```csharp
using Azrng.EventBus.Core.Abstractions;
using Contracts;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRabbitMqEventBus(builder.Configuration.GetRequiredSection("RabbitMQ"));

var app = builder.Build();
app.MapPost("/orders/{id:int}", async (int id, IEventBus bus, CancellationToken ct) =>
{
    var message = new OrderCreated { OrderId = id };
    await bus.PublishAsync(message, ct);
    return Results.Accepted(value: new { EventId = message.Id });
});
app.Run();
```

向订单服务发送 `POST /orders/123`，可在库存服务日志中核对订单号和响应中的事件 ID。若通知服务也要收到同一事件，给它设置独立的 `SubscriptionClientName`。同名队列的多个实例会分摊消息。

- 成功表示代理已确认且消息未被退回。消费者可能还没有处理这条消息。
- 没有队列匹配时抛出 `InvalidOperationException`，包含路由键、消息 ID 和退信原因。未路由不会自动重试。
- 临时故障会按配置重试。确认丢失、超时、断线或停机重投可能造成重复处理，请按事件 `Id` 做幂等控制。调用方取消不保证撤回已发送的消息。

## 同时发布本地和分布式事件

仅注册 RabbitMQ 时，`IEventBus` 和 `IDistributedEventBus` 指向同一个实例。同时注册 InMemory 2.0.0 时，请注入 `ILocalEventBus` 和 `IDistributedEventBus` 分别发布。此时解析 `IEventBus` 会抛出 `InvalidOperationException`，注册顺序不会改变结果。

本地订阅不会触发 RabbitMQ 队列配置或绑定。若两个总线都扫描同一个程序集，它们会各自订阅其中的所有处理器。建议分别显式订阅，或分程序集扫描。参见 [双总线示例](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.InMemory/README.md)。

## 配置

配置节和委托使用相同的选项。示例宿主可以通过环境变量 `RabbitMQ__HostName`、`RabbitMQ__Port` 等覆盖连接信息。生产凭据通过宿主的密钥配置提供。

| 选项 | 默认值 | 说明 |
| --- | --- | --- |
| ConnectionString | 未设置 | AMQP 或 AMQPS URI，优先于以下五个连接参数 |
| HostName / Port | localhost / 5672 | RabbitMQ 主机与 AMQP 端口 |
| VirtualHost | / | 虚拟主机 |
| UserName / Password | guest / guest | 仅用于本地开发 |
| ExchangeName | direct_exchange | 持久化 direct 交换机 |
| SubscriptionClientName | 空 | 注册订阅时必填 |
| DeadLetterExchangeName | 消费队列名加 .dlx | 持久化 fanout 交换机，显式配置优先 |
| DeadLetterQueueName | 消费队列名加 .dlq | 保存处理失败的消息，显式配置优先 |
| PrefetchCount | 1 | 每个消费者的未确认消息上限，取值 1 到 65535 |
| RetryCount | 10 | 首次发布失败后的最大重试次数，0 禁用重试 |

同一消息的处理器按注册顺序共享一个作用域，串行执行。普通处理器异常不阻止其余处理器执行。任一失败时整条消息进入死信队列，需自行排查和重放。宿主停机取消的未确认消息由代理重投。

## 2.0.0 变更

发布等待确认，未路由抛异常。交换机持久化，连接、通道或消费者中断后重建。新增连接字符串、配置节注册、纯发布模式和预取控制，默认按消费队列隔离死信资源。多处理器改为串行执行。提供 `IDistributedEventBus`，支持与本地总线共存。

**部署前请确认资源名称。** 现有同名非持久化交换机或参数不同的队列会触发 406。本包不会迁移或删除已有资源，建议为新部署使用一组匹配的新名称。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.RabbitMQ/CHANGELOG.md) · [示例宿主](https://github.com/azrng/nuget-packages/tree/master/src/Services/NewRabbitMQEventBusSample)
