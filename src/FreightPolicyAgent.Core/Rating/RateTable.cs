namespace FreightPolicyAgent.Core.Rating;

/// <summary>Carrier tariff used to price LTL shipments (see data/tms/rates.json and POL-008).</summary>
public sealed record RateTable(
    string Currency,
    decimal MinimumCharge,
    decimal FuelSurchargePercent,
    decimal GuaranteedSurchargePercent,
    decimal MaxWeightLb,
    int MaxHandlingUnits,
    int QuoteValidityDays,
    IReadOnlyList<ZoneBand> ZoneBands,
    IReadOnlyList<ClassMultiplier> ClassMultipliers,
    IReadOnlyList<AccessorialFee> Accessorials);

public sealed record ZoneBand(int ZoneDistance, decimal BaseRatePerCwt, int TransitDaysMin, int TransitDaysMax);

public sealed record ClassMultiplier(decimal FreightClass, decimal Multiplier);

public sealed record AccessorialFee(string Code, string Name, decimal Fee);
