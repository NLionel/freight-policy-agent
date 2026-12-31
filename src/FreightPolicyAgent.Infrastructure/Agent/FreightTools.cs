using System.ComponentModel;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Core.Tracking;
using Microsoft.SemanticKernel;

namespace FreightPolicyAgent.Infrastructure.Agent;

/// <summary>
/// Semantic Kernel plugin: the functions the model can call. Names and descriptions are part of the prompt,
/// so they say when to use each tool, not only what it does. Results are small DTOs with enums as text.
/// </summary>
public sealed class FreightTools(
    RateCalculator rateCalculator,
    IShipmentRepository shipments,
    IPolicyRetriever retriever,
    AgentTurnTrace trace)
{
    public const string PluginName = "freight";
    public const int PolicyExcerptsPerSearch = 5;

    [KernelFunction("get_quote")]
    [Description("Prices an LTL shipment with Contoso Freight's tariff. Use it for the price or transit time of any specific shipment; never calculate prices yourself.")]
    public QuoteToolResult GetQuote(
        [Description("Origin 5-digit US ZIP code")] string originZip,
        [Description("Destination 5-digit US ZIP code")] string destinationZip,
        [Description("Total weight in pounds")] decimal weightLb,
        [Description("NMFC freight class, for example 70 or 77.5")] decimal freightClass,
        [Description("Number of pallets, crates or other handling units")] int handlingUnits,
        [Description("Standard or Guaranteed")] ServiceLevel serviceLevel = ServiceLevel.Standard,
        [Description("Accessorial codes: LIFTGATE_PICKUP, LIFTGATE_DELIVERY, RESIDENTIAL_DELIVERY, INSIDE_DELIVERY, LIMITED_ACCESS, APPOINTMENT, NOTIFY_BEFORE_DELIVERY, HAZMAT")]
        string[]? accessorials = null)
    {
        var result = rateCalculator.Calculate(new QuoteRequest(
            originZip, destinationZip, weightLb, freightClass, handlingUnits, serviceLevel, accessorials));

        return QuoteToolResult.From(result);
    }

    [KernelFunction("track_shipment")]
    [Description("Gets the status, route, dates, accessorials and tracking events of a shipment by its PRO number, for example CF-1004.")]
    public async Task<ShipmentToolResult> TrackShipmentAsync(
        [Description("PRO number of the shipment")] string proNumber,
        CancellationToken cancellationToken = default)
    {
        var shipment = await shipments.FindByProNumberAsync(proNumber, cancellationToken);
        return ShipmentToolResult.From(proNumber, shipment);
    }

    [KernelFunction("search_policies")]
    [Description("Searches Contoso Freight's policies: classification, accessorial fees, packaging, hazardous materials, claims and liability, service levels and transit, detention, storage, redelivery and pricing rules. Call it for any rule, fee, limit or deadline.")]
    public async Task<IReadOnlyList<PolicyExcerpt>> SearchPoliciesAsync(
        [Description("Search query in English, written with policy terms (for example 'concealed damage delivery receipt' rather than 'my box arrived broken')")]
        string query,
        CancellationToken cancellationToken = default)
    {
        var result = await retriever.SearchAsync(query, PolicyExcerptsPerSearch, cancellationToken);
        trace.AddSearch(result);

        return result.Passages.Select(p => new PolicyExcerpt(p.Chunk.Id, p.Chunk.Citation, p.Chunk.Content)).ToList();
    }
}

public sealed record PolicyExcerpt(string Id, string Source, string Content);

public sealed record QuoteLineDto(string Code, string Description, decimal Amount);

public sealed record QuoteToolResult(
    bool Success,
    string? RejectionReason,
    decimal? Total,
    string? Currency,
    string? ServiceLevel,
    string? TransitBusinessDays,
    DateTimeOffset? ValidUntil,
    IReadOnlyList<QuoteLineDto> Lines)
{
    public static QuoteToolResult From(QuoteResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.Quote is not { } quote)
        {
            return new QuoteToolResult(false, result.RejectionReason, null, null, null, null, null, []);
        }

        return new QuoteToolResult(
            true,
            null,
            quote.Total,
            quote.Currency,
            quote.ServiceLevel.ToString(),
            $"{quote.TransitDaysMin}-{quote.TransitDaysMax}",
            quote.ValidUntil,
            quote.Lines.Select(l => new QuoteLineDto(l.Code, l.Description, l.Amount)).ToList());
    }
}

public sealed record TrackingEventDto(DateTimeOffset Timestamp, string Status, string Location, string Description);

public sealed record ShipmentToolResult(
    bool Found,
    string ProNumber,
    string? Status = null,
    string? Origin = null,
    string? Destination = null,
    int? HandlingUnits = null,
    decimal? WeightLb = null,
    decimal? FreightClass = null,
    string? ServiceLevel = null,
    IReadOnlyList<string>? Accessorials = null,
    DateOnly? PickupDate = null,
    DateOnly? EstimatedDelivery = null,
    DateTimeOffset? DeliveredAt = null,
    IReadOnlyList<TrackingEventDto>? Events = null)
{
    public static ShipmentToolResult From(string proNumber, Shipment? shipment)
    {
        if (shipment is null)
        {
            return new ShipmentToolResult(false, proNumber);
        }

        return new ShipmentToolResult(
            true,
            shipment.ProNumber,
            shipment.Status.ToString(),
            $"{shipment.Origin.City}, {shipment.Origin.State} {shipment.Origin.PostalCode}",
            $"{shipment.Destination.City}, {shipment.Destination.State} {shipment.Destination.PostalCode}",
            shipment.HandlingUnits,
            shipment.WeightLb,
            shipment.FreightClass,
            shipment.ServiceLevel.ToString(),
            shipment.Accessorials,
            shipment.PickupDate,
            shipment.EstimatedDelivery,
            shipment.DeliveredAt,
            shipment.Events.Select(e => new TrackingEventDto(e.Timestamp, e.Status.ToString(), e.Location, e.Description)).ToList());
    }
}
