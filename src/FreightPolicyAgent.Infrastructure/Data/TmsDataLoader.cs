using System.Text.Json;
using System.Text.Json.Serialization;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Core.Tracking;

namespace FreightPolicyAgent.Infrastructure.Data;

/// <summary>Loads the sample TMS data (data/tms). It stands in for a real TMS API in this demo.</summary>
public static class TmsDataLoader
{
    public const string ConfigurationKey = "Data:RootPath";

    public static string DefaultRootPath => Path.Combine(AppContext.BaseDirectory, "data");

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static RateTable LoadRateTable(string rootPath) =>
        Load<RateTable>(Path.Combine(rootPath, "tms", "rates.json"));

    public static IReadOnlyList<Shipment> LoadShipments(string rootPath) =>
        Load<List<Shipment>>(Path.Combine(rootPath, "tms", "shipments.json"));

    private static T Load<T>(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"TMS data file not found: {path}", path);
        }

        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidDataException($"TMS data file is empty: {path}");
    }
}
