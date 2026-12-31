namespace FreightPolicyAgent.Core.Usage;

/// <summary>List price of one model in USD per 1M tokens. Embedding models only have an input price.</summary>
public sealed class ModelPrice
{
    public decimal? InputPerMillion { get; set; }

    /// <summary>Falls back to <see cref="InputPerMillion"/> when it is not set, so the estimate is never too low.</summary>
    public decimal? CachedInputPerMillion { get; set; }

    public decimal? OutputPerMillion { get; set; }
}

public sealed class PricingOptions
{
    public const string SectionName = "Pricing";

    /// <summary>Where the prices were taken from, and when. Prices change: review them from time to time.</summary>
    public string? Source { get; set; }

    public DateOnly? AsOf { get; set; }

    /// <summary>Prices by deployment name (infra/main.bicep names each deployment after its model).</summary>
    public Dictionary<string, ModelPrice> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Turns tokens into an estimated cost at list prices. It returns null when a price is missing:
/// a partial amount would look like a real one.
/// </summary>
public sealed class CostEstimator
{
    private const decimal Million = 1_000_000m;

    private readonly ModelPrice? _chat;
    private readonly ModelPrice? _embedding;

    public CostEstimator(PricingOptions pricing, string chatDeployment, string embeddingDeployment)
    {
        ArgumentNullException.ThrowIfNull(pricing);

        var negative = pricing.Models
            .Where(m => m.Value.InputPerMillion < 0 || m.Value.CachedInputPerMillion < 0 || m.Value.OutputPerMillion < 0)
            .Select(m => m.Key)
            .ToList();
        if (negative.Count > 0)
        {
            throw new InvalidOperationException($"'{PricingOptions.SectionName}' has negative prices: {string.Join(", ", negative)}");
        }

        _chat = Find(pricing, chatDeployment);
        _embedding = Find(pricing, embeddingDeployment);
    }

    /// <summary>True when every price needed for a full estimate is configured.</summary>
    public bool HasPrices =>
        _chat is { InputPerMillion: not null, OutputPerMillion: not null } && _embedding is { InputPerMillion: not null };

    public decimal? Estimate(TokenUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);

        // null + anything = null: one missing price makes the whole estimate null
        return Cost(usage.InputTokens - usage.CachedInputTokens, _chat?.InputPerMillion)
            + Cost(usage.CachedInputTokens, _chat?.CachedInputPerMillion ?? _chat?.InputPerMillion)
            + Cost(usage.OutputTokens, _chat?.OutputPerMillion)
            + Cost(usage.EmbeddingTokens, _embedding?.InputPerMillion);
    }

    // No tokens cost nothing, even without a price
    private static decimal? Cost(int tokens, decimal? pricePerMillion) =>
        tokens == 0 ? 0m : tokens * pricePerMillion / Million;

    private static ModelPrice? Find(PricingOptions pricing, string deployment) =>
        pricing.Models.FirstOrDefault(m => m.Key.Equals(deployment, StringComparison.OrdinalIgnoreCase)).Value;
}
