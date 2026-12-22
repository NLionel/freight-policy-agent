using static System.FormattableString;

namespace FreightPolicyAgent.Core.Rating;

/// <summary>Prices an LTL shipment following POL-008. Pure and deterministic, apart from the injected clock.</summary>
public sealed class RateCalculator(RateTable rateTable, TimeProvider timeProvider)
{
    private const string Hazmat = "HAZMAT";
    private const string ResidentialDelivery = "RESIDENTIAL_DELIVERY";

    public QuoteResult Calculate(QuoteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryGetZone(request.OriginPostalCode, out var originZone))
        {
            return QuoteResult.Rejected($"Origin postal code '{request.OriginPostalCode}' must be a 5-digit US ZIP code.");
        }

        if (!TryGetZone(request.DestinationPostalCode, out var destinationZone))
        {
            return QuoteResult.Rejected($"Destination postal code '{request.DestinationPostalCode}' must be a 5-digit US ZIP code.");
        }

        if (request.WeightLb <= 0 || request.HandlingUnits < 1)
        {
            return QuoteResult.Rejected("Weight and number of handling units must be greater than zero.");
        }

        if (request.WeightLb > rateTable.MaxWeightLb || request.HandlingUnits > rateTable.MaxHandlingUnits)
        {
            return QuoteResult.Rejected(Invariant(
                $"Shipments over {rateTable.MaxWeightLb:N0} lb or {rateTable.MaxHandlingUnits} handling units need a volume quote (POL-008)."));
        }

        var classMultiplier = rateTable.ClassMultipliers.FirstOrDefault(c => c.FreightClass == request.FreightClass);
        if (classMultiplier is null)
        {
            return QuoteResult.Rejected(Invariant($"Freight class {request.FreightClass} is not a valid NMFC class (POL-001)."));
        }

        var codes = (request.Accessorials ?? [])
            .Select(code => code.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        var fees = new List<AccessorialFee>();
        foreach (var code in codes)
        {
            var fee = rateTable.Accessorials.FirstOrDefault(a => a.Code == code);
            if (fee is null)
            {
                var valid = string.Join(", ", rateTable.Accessorials.Select(a => a.Code));
                return QuoteResult.Rejected($"Unknown accessorial '{code}'. Valid codes: {valid}.");
            }

            fees.Add(fee);
        }

        if (codes.Contains(Hazmat))
        {
            if (request.ServiceLevel == ServiceLevel.Guaranteed)
            {
                return QuoteResult.Rejected("Guaranteed service is not available for hazardous materials (POL-004).");
            }

            if (codes.Contains(ResidentialDelivery))
            {
                return QuoteResult.Rejected("Residential delivery is not available for hazardous materials (POL-004).");
            }
        }

        var zoneDistance = Math.Abs(originZone - destinationZone);
        var band = rateTable.ZoneBands.FirstOrDefault(b => b.ZoneDistance == zoneDistance);
        if (band is null)
        {
            return QuoteResult.Rejected(Invariant($"No rate is published for zone distance {zoneDistance}."));
        }

        var lines = new List<QuoteLine>();

        var calculatedLinehaul = Round(request.WeightLb / 100m * band.BaseRatePerCwt * classMultiplier.Multiplier);
        var linehaul = Math.Max(calculatedLinehaul, rateTable.MinimumCharge);
        lines.Add(calculatedLinehaul < rateTable.MinimumCharge
            ? new QuoteLine("MINIMUM_CHARGE", Invariant($"Minimum charge (calculated linehaul {calculatedLinehaul:0.00})"), linehaul)
            : new QuoteLine("LINEHAUL", Invariant($"Linehaul: {request.WeightLb:0.##} lb, class {request.FreightClass}, zone distance {zoneDistance}"), linehaul));

        lines.Add(new QuoteLine(
            "FUEL",
            Invariant($"Fuel surcharge {rateTable.FuelSurchargePercent}% of linehaul"),
            Round(linehaul * rateTable.FuelSurchargePercent / 100m)));

        if (request.ServiceLevel == ServiceLevel.Guaranteed)
        {
            lines.Add(new QuoteLine(
                "GUARANTEED",
                Invariant($"Guaranteed surcharge {rateTable.GuaranteedSurchargePercent}% of linehaul"),
                Round(linehaul * rateTable.GuaranteedSurchargePercent / 100m)));
        }

        lines.AddRange(fees.Select(f => new QuoteLine(f.Code, f.Name, f.Fee)));

        var now = timeProvider.GetUtcNow();
        return QuoteResult.Success(new Quote(
            lines,
            lines.Sum(l => l.Amount),
            rateTable.Currency,
            request.ServiceLevel,
            band.TransitDaysMin,
            band.TransitDaysMax,
            now,
            now.AddDays(rateTable.QuoteValidityDays)));
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    // First digit of the US ZIP code: 0-1 Northeast, 2-3 Southeast, 4-5 Midwest, 6-7 South Central, 8-9 West
    private static bool TryGetZone(string postalCode, out int zone)
    {
        zone = 0;
        if (postalCode is not { Length: 5 } || !postalCode.All(char.IsAsciiDigit))
        {
            return false;
        }

        zone = (postalCode[0] - '0') / 2;
        return true;
    }
}
