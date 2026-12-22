using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Infrastructure.Data;

namespace FreightPolicyAgent.Tests;

public class RateCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);
    private static readonly RateTable Rates = TmsDataLoader.LoadRateTable(TestData.RootPath);

    private static RateCalculator Calculator() => new(Rates, new FixedTimeProvider(Now));

    private static decimal Amount(Quote quote, string code) => Assert.Single(quote.Lines, l => l.Code == code).Amount;

    [Fact]
    public void Standard_quote_is_linehaul_plus_fuel()
    {
        // Dallas (zone 3) -> Atlanta (zone 1): distance 2, $29.50/cwt, class 70 x1.33
        var result = Calculator().Calculate(new QuoteRequest("75201", "30303", 1850m, 70m, 3));

        Assert.True(result.IsSuccess, result.RejectionReason);
        var quote = result.Quote!;
        Assert.Equal(725.85m, Amount(quote, "LINEHAUL"));
        Assert.Equal(206.87m, Amount(quote, "FUEL"));
        Assert.Equal(932.72m, quote.Total);
        Assert.Equal((3, 4), (quote.TransitDaysMin, quote.TransitDaysMax));
        Assert.Equal(Now.AddDays(7), quote.ValidUntil);
    }

    [Fact]
    public void Small_shipment_pays_the_minimum_charge()
    {
        var result = Calculator().Calculate(new QuoteRequest("10001", "10002", 150m, 50m, 1));

        var quote = result.Quote!;
        Assert.Equal(145.00m, Amount(quote, "MINIMUM_CHARGE"));
        Assert.Equal(41.33m, Amount(quote, "FUEL"));
        Assert.Equal(186.33m, quote.Total);
    }

    [Fact]
    public void Guaranteed_service_and_accessorials_are_added()
    {
        var request = new QuoteRequest("07105", "02118", 4200m, 55m, 5, ServiceLevel.Guaranteed, ["appointment"]);

        var quote = Calculator().Calculate(request).Quote!;

        Assert.Equal(839.16m, Amount(quote, "LINEHAUL"));
        Assert.Equal(239.16m, Amount(quote, "FUEL"));
        Assert.Equal(184.62m, Amount(quote, "GUARANTEED"));
        Assert.Equal(35.00m, Amount(quote, "APPOINTMENT"));
        Assert.Equal(1297.94m, quote.Total);
    }

    [Theory]
    [InlineData("7520", "30303", 1000, 70, 1, "5-digit")]
    [InlineData("75201", "3030A", 1000, 70, 1, "5-digit")]
    [InlineData("75201", "30303", 12000, 70, 1, "volume quote")]
    [InlineData("75201", "30303", 1000, 70, 7, "volume quote")]
    [InlineData("75201", "30303", 1000, 72, 1, "not a valid NMFC class")]
    [InlineData("75201", "30303", 0, 70, 1, "greater than zero")]
    public void Invalid_requests_are_rejected_with_a_reason(
        string origin, string destination, double weightLb, double freightClass, int handlingUnits, string expected)
    {
        var result = Calculator().Calculate(new QuoteRequest(origin, destination, (decimal)weightLb, (decimal)freightClass, handlingUnits));

        Assert.False(result.IsSuccess);
        Assert.Contains(expected, result.RejectionReason);
    }

    [Fact]
    public void Unknown_accessorial_is_rejected_listing_valid_codes()
    {
        var result = Calculator().Calculate(new QuoteRequest("75201", "30303", 500m, 70m, 1, Accessorials: ["WHITE_GLOVE"]));

        Assert.False(result.IsSuccess);
        Assert.Contains("LIFTGATE_DELIVERY", result.RejectionReason);
    }

    [Fact]
    public void Hazmat_cannot_be_guaranteed()
    {
        var result = Calculator().Calculate(
            new QuoteRequest("98108", "97218", 300m, 150m, 1, ServiceLevel.Guaranteed, ["HAZMAT"]));

        Assert.Contains("POL-004", result.RejectionReason);
    }

    [Fact]
    public void Hazmat_cannot_be_delivered_to_a_residence()
    {
        var result = Calculator().Calculate(
            new QuoteRequest("98108", "97218", 300m, 150m, 1, Accessorials: ["HAZMAT", "RESIDENTIAL_DELIVERY"]));

        Assert.Contains("POL-004", result.RejectionReason);
    }
}
