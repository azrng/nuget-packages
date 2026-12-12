using Azrng.EventBus.Core.Events;

namespace NewRabbitMQEventBusSample;

public class OrderIntegrationEvent(int OrderId, IEnumerable<string> OrderStockItems)
    : IntegrationEvent
{
    public int OrderId { get; set; } = OrderId;

    public IEnumerable<string> OrderStockItems { get; set; } = OrderStockItems;
}
