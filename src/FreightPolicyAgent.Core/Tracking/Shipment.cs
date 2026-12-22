using FreightPolicyAgent.Core.Rating;

namespace FreightPolicyAgent.Core.Tracking;

public enum ShipmentStatus
{
    Booked,
    PickedUp,
    InTransit,
    OutForDelivery,
    Delivered,
    Exception,
}

public sealed record Place(string City, string State, string PostalCode);

public sealed record TrackingEvent(DateTimeOffset Timestamp, ShipmentStatus Status, string Location, string Description);

public sealed record Shipment(
    string ProNumber,
    ShipmentStatus Status,
    Place Origin,
    Place Destination,
    int HandlingUnits,
    decimal WeightLb,
    decimal FreightClass,
    ServiceLevel ServiceLevel,
    IReadOnlyList<string> Accessorials,
    DateOnly PickupDate,
    DateOnly EstimatedDelivery,
    DateTimeOffset? DeliveredAt,
    IReadOnlyList<TrackingEvent> Events);

public interface IShipmentRepository
{
    Task<Shipment?> FindByProNumberAsync(string proNumber, CancellationToken cancellationToken = default);
}
