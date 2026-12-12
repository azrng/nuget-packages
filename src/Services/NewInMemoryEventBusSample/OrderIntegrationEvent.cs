using Azrng.EventBus.Core.Events;

namespace NewInMemoryEventBusSample;

public class OrderIntegrationEvent(int orderId, IEnumerable<string> orderStockItems)
    : IntegrationEvent
{
    public int OrderId { get; } = orderId;

    public IEnumerable<string> OrderStockItems { get; } = orderStockItems;
}
