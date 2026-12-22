namespace FreightPolicyAgent.Core.Rating;

public enum ServiceLevel
{
    Standard,
    Guaranteed,
}

public sealed record QuoteRequest(
    string OriginPostalCode,
    string DestinationPostalCode,
    decimal WeightLb,
    decimal FreightClass,
    int HandlingUnits,
    ServiceLevel ServiceLevel = ServiceLevel.Standard,
    IReadOnlyList<string>? Accessorials = null);

public sealed record QuoteLine(string Code, string Description, decimal Amount);

public sealed record Quote(
    IReadOnlyList<QuoteLine> Lines,
    decimal Total,
    string Currency,
    ServiceLevel ServiceLevel,
    int TransitDaysMin,
    int TransitDaysMax,
    DateTimeOffset QuotedAt,
    DateTimeOffset ValidUntil);

/// <summary>
/// A business rejection (invalid ZIP, volume shipment, hazmat restriction...) is an expected outcome, not an exception:
/// the agent relays the reason to the user.
/// </summary>
public sealed record QuoteResult(Quote? Quote, string? RejectionReason)
{
    public bool IsSuccess => Quote is not null;

    public static QuoteResult Success(Quote quote) => new(quote, null);

    public static QuoteResult Rejected(string reason) => new(null, reason);
}
