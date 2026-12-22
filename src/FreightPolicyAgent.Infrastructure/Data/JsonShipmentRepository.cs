using FreightPolicyAgent.Core.Tracking;

namespace FreightPolicyAgent.Infrastructure.Data;

public sealed class JsonShipmentRepository(IEnumerable<Shipment> shipments) : IShipmentRepository
{
    private readonly Dictionary<string, Shipment> _byProNumber =
        shipments.ToDictionary(s => s.ProNumber, StringComparer.OrdinalIgnoreCase);

    public Task<Shipment?> FindByProNumberAsync(string proNumber, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proNumber);
        return Task.FromResult(_byProNumber.GetValueOrDefault(proNumber.Trim()));
    }
}
