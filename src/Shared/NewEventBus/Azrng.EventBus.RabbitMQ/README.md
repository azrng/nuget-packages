# Azrng.EventBus.RabbitMQ

在 .NET 8、9、10 的 Generic Host 或 ASP.NET Core 中使用 RabbitMQ 发布和订阅集成事件。宿主管理连接、交换机、消费队列、重连及停机。使用 RabbitMQ.Client 6.5.0，未声明 Native AOT 兼容。

```shell
dotnet add package Azrng.EventBus.RabbitMQ --version 2.0.0
```

## 连接 RabbitMQ

下面两种方式任选一种。不同服务使用不同的 `SubscriptionClientName`，同一服务的多个实例共享一个队列。纯发布方可以省略队列名。

### 在 appsettings.json 中分项配置

```json
{
  "RabbitMQ": {
    "HostName": "localhost",
    "Port": 5672,
    "VirtualHost": "/",
    "UserName": "guest",
    "Password": "guest",
    "SubscriptionClientName": "orders"
  }
}
```

以上是本机开发默认值，使用默认连接时只需保留 `SubscriptionClientName`。连接远程实例时替换主机、AMQP 端口、虚拟主机和账号，密码可通过环境变量 `RabbitMQ__Password` 提供。

### 使用 AMQP 连接字符串

已有连接字符串时，在 `appsettings.json` 中使用 `ConnectionStrings:RabbitMQ`。下面的示例使用本机默认账号，`%2F` 表示默认虚拟主机 `/`。

```json
{
  "ConnectionStrings": {
    "RabbitMQ": "amqp://guest:guest@localhost:5672/%2F"
  },
  "RabbitMQ": {
    "SubscriptionClientName": "orders"
  }
}
```

带账号的格式为 `amqp://用户名:密码@主机:端口/虚拟主机`。例如虚拟主机名为 `orders` 时路径写作 `/orders`，密码中的 `@` 写作 `%40`。部署时可通过环境变量 `ConnectionStrings__RabbitMQ` 提供完整 URI，避免把真实凭据写进文件。

**使用连接字符串时需要额外注册连接工厂。** 2.0.0 不会自动读取 `RabbitMQ:ConnectionString`。在下方 `Program.cs` 的 `CreateBuilder` 之后、`AddRabbitMqEventBus` 之前插入这段代码。连接参数由 URI 提供，队列名等总线选项仍从 `RabbitMQ` 节读取。

```csharp
var uri = builder.Configuration.GetConnectionString("RabbitMQ")
    ?? throw new InvalidOperationException("缺少 ConnectionStrings:RabbitMQ");

builder.Services.AddSingleton<RabbitMQ.Client.IConnectionFactory>(
    new RabbitMQ.Client.ConnectionFactory
    {
        Uri = new Uri(uri),
        DispatchConsumersAsync = true,
        AutomaticRecoveryEnabled = false // 由事件总线负责重连
    });
```

## 订阅事件

在 `Program.cs` 中注册事件总线和处理器。以下示例使用分项配置。

```csharp
using Azrng.EventBus.Core.Abstractions;
using Azrng.EventBus.Core.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRabbitMqEventBus(builder.Configuration.GetRequiredSection("RabbitMQ"))
    .AddSubscription<OrderCreated, OrderCreatedHandler>();

var app = builder.Build();
app.MapPost("/orders/{id:int}", async (int id, IEventBus bus, CancellationToken ct) =>
{
    await bus.PublishAsync(new OrderCreated { OrderId = id }, ct);
    return Results.Accepted();
});
app.Run();

public sealed class OrderCreated : IntegrationEvent
{
    public int OrderId { get; init; }
}

public sealed class OrderCreatedHandler(ILogger<OrderCreatedHandler> logger)
    : IIntegrationEventHandler<OrderCreated>
{
    public Task Handle(OrderCreated message, CancellationToken cancellationToken)
    {
        logger.LogInformation("收到订单事件 {OrderId}", message.OrderId);
        return Task.CompletedTask;
    }
}
```

处理器较多时，可以将 `.AddSubscription<...>()` 换成 `.AddAutoSubscription(typeof(OrderCreatedHandler).Assembly)`。不要重复注册同一处理器。需要自定义 JSON 时，在构建器上调用 `.ConfigureJsonOptions(...)`。

## 只发布事件

未注册任何订阅时只声明业务交换机，无需队列名。使用连接字符串时保留上面的连接工厂注册，随后调用 `builder.Services.AddRabbitMqEventBus(_ => { });` 即可。使用分项配置时可以直接指定主机。

```csharp
builder.Services.AddRabbitMqEventBus(options => options.HostName = "localhost");
```

在宿主启动后注入 `IEventBus` 并调用 `await bus.PublishAsync(message, cancellationToken)`。首次部署时应先启动订阅方，确保目标队列和绑定已创建。

- 成功表示代理已确认且消息未被退回。消费者可能还没有处理这条消息。
- 没有队列匹配时抛出 `InvalidOperationException`，包含路由键、消息 ID 和退信原因。未路由不会自动重试。
- 临时故障会按配置重试。确认丢失、超时、断线或停机重投可能造成重复处理，请按事件 `Id` 做幂等控制。调用方取消不保证撤回已发送的消息。
- 路由键是事件类型的简单名称。发布方与消费方需保持类型名、消息结构和交换机一致。

## 配置

配置节和委托使用相同的选项。示例宿主可以通过环境变量 `RabbitMQ__HostName`、`RabbitMQ__Port` 等覆盖连接信息。生产凭据通过宿主的密钥配置提供。

| 选项 | 默认值 | 说明 |
| --- | --- | --- |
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

发布等待确认，未路由抛异常。交换机持久化，连接、通道或消费者中断后重建。新增配置节注册、纯发布模式和预取控制，默认按消费队列隔离死信资源。多处理器改为串行执行。

**部署前请确认资源名称。** 现有同名非持久化交换机或参数不同的队列会触发 406。本包不会迁移或删除已有资源，建议为新部署使用一组匹配的新名称。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/NewEventBus/Azrng.EventBus.RabbitMQ/CHANGELOG.md) · [示例宿主](https://github.com/azrng/nuget-packages/tree/master/src/Services/NewRabbitMQEventBusSample)
