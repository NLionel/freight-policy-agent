using FreightPolicyAgent.Infrastructure.Data;
using static System.FormattableString;

namespace FreightPolicyAgent.Tests;

/// <summary>
/// The agent can answer about prices from two sources: the rate table (quote tool) and the policies (RAG).
/// These tests keep both sources consistent, so the model is never grounded on contradicting facts.
/// </summary>
public class SampleDataTests
{
    private static readonly string[] PolicyFiles = Directory.GetFiles(TestData.PoliciesPath, "*.md");

    private static string Policy(string id) =>
        File.ReadAllText(Assert.Single(PolicyFiles, f => Path.GetFileName(f).StartsWith(id, StringComparison.Ordinal)));

    [Fact]
    public void Every_policy_declares_its_id_and_has_sections()
    {
        Assert.NotEmpty(PolicyFiles);

        foreach (var file in PolicyFiles)
        {
            var text = File.ReadAllText(file);
            var id = Path.GetFileName(file)[..7]; // POL-001

            Assert.Contains($"Policy ID: {id}", text);
            Assert.Contains("\n## ", text.ReplaceLineEndings("\n"));
        }
    }

    [Fact]
    public void Accessorial_fees_match_between_rates_and_policy()
    {
        var rates = TmsDataLoader.LoadRateTable(TestData.RootPath);
        var lines = Policy("POL-002").Split('\n');

        foreach (var accessorial in rates.Accessorials)
        {
            Assert.Contains(lines, l => l.Contains($"`{accessorial.Code}`", StringComparison.Ordinal)
                && l.Contains(Invariant($"${accessorial.Fee:0.00}"), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Pricing_rules_match_between_rates_and_policy()
    {
        var rates = TmsDataLoader.LoadRateTable(TestData.RootPath);
        var text = Policy("POL-008");

        Assert.Contains(Invariant($"${rates.MinimumCharge:0.00}"), text);
        Assert.Contains(Invariant($"{rates.FuelSurchargePercent}% of linehaul"), text);
        Assert.Contains(Invariant($"{rates.GuaranteedSurchargePercent}% of linehaul"), text);
        Assert.Contains(Invariant($"{rates.MaxWeightLb:N0} lb"), text);
        Assert.Contains(Invariant($"{rates.MaxHandlingUnits} handling units"), text);
        Assert.Contains(Invariant($"valid for {rates.QuoteValidityDays} days"), text);
    }

    [Fact]
    public void Shipments_use_valid_classes_and_accessorials()
    {
        var rates = TmsDataLoader.LoadRateTable(TestData.RootPath);
        var shipments = TmsDataLoader.LoadShipments(TestData.RootPath);

        Assert.NotEmpty(shipments);
        foreach (var shipment in shipments)
        {
            Assert.Contains(rates.ClassMultipliers, c => c.FreightClass == shipment.FreightClass);
            Assert.All(shipment.Accessorials, code => Assert.Contains(rates.Accessorials, a => a.Code == code));
            Assert.NotEmpty(shipment.Events);
        }
    }

    [Fact]
    public async Task Shipment_lookup_ignores_case_and_spaces()
    {
        var repository = new JsonShipmentRepository(TmsDataLoader.LoadShipments(TestData.RootPath));

        var shipment = await repository.FindByProNumberAsync(" cf-1004 ");

        Assert.NotNull(shipment);
        Assert.Equal("CF-1004", shipment.ProNumber);
    }
}
