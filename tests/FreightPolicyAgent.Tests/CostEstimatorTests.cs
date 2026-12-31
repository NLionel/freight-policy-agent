using FreightPolicyAgent.Core.Usage;
using Microsoft.Extensions.Configuration;

namespace FreightPolicyAgent.Tests;

public class CostEstimatorTests
{
    private const string Chat = TestPricing.ChatDeployment;
    private const string Embedding = TestPricing.EmbeddingDeployment;

    [Fact]
    public void Usage_adds_up_field_by_field()
    {
        var total = new TokenUsage(1, 100, 20, 30, 10, 5) + new TokenUsage(2, 200, 40, 60, 20, 7);

        Assert.Equal(new TokenUsage(3, 300, 60, 90, 30, 12), total);
    }

    [Fact]
    public void Cached_input_is_discounted_and_reasoning_is_not_charged_twice()
    {
        // 800 x 1.00 + 200 x 0.10 + 500 x 10.00 + 100 x 0.50 = 5,870 per million. Reasoning is already in the output
        var cost = TestPricing.Estimator.Estimate(new TokenUsage(1, 1000, 200, 500, 400, 100));

        Assert.Equal(0.00587m, cost);
    }

    [Fact]
    public void Cached_input_without_its_own_price_uses_the_input_price()
    {
        var estimator = Create(new ModelPrice { InputPerMillion = 1m, OutputPerMillion = 10m }, null);

        Assert.Equal(0.001m, estimator.Estimate(new TokenUsage(InputTokens: 1000, CachedInputTokens: 200)));
    }

    [Fact]
    public void A_missing_price_gives_no_cost_instead_of_a_partial_one()
    {
        var chatOnly = Create(new ModelPrice { InputPerMillion = 1m, OutputPerMillion = 10m }, null);
        var noOutputPrice = Create(new ModelPrice { InputPerMillion = 1m }, new ModelPrice { InputPerMillion = 1m });
        var nothing = Create(null, null);

        Assert.Null(chatOnly.Estimate(new TokenUsage(InputTokens: 1000, EmbeddingTokens: 10)));
        Assert.Null(noOutputPrice.Estimate(new TokenUsage(InputTokens: 1000, OutputTokens: 10)));
        Assert.Null(nothing.Estimate(new TokenUsage(InputTokens: 1000)));
        Assert.False(chatOnly.HasPrices);
        Assert.False(noOutputPrice.HasPrices);
        Assert.False(nothing.HasPrices);
    }

    [Fact]
    public void Negative_prices_fail_at_startup()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Create(new ModelPrice { InputPerMillion = -1m }, null));

        Assert.Contains(Chat, ex.Message);
    }

    [Fact]
    public void Appsettings_has_a_dated_price_for_both_models()
    {
        var pricing = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build()
            .GetSection(PricingOptions.SectionName)
            .Get<PricingOptions>()!;
        var estimator = new CostEstimator(pricing, Chat, Embedding);

        Assert.True(estimator.HasPrices);
        Assert.Equal(new DateOnly(2026, 12, 30), pricing.AsOf);
        Assert.StartsWith("https://azure.microsoft.com/", pricing.Source);

        // 1M input (0.25) + 1M output (2.00) + 1M embedding (0.02)
        Assert.Equal(2.27m, estimator.Estimate(new TokenUsage(1, 1_000_000, 0, 1_000_000, 0, 1_000_000)));
    }

    private static CostEstimator Create(ModelPrice? chat, ModelPrice? embedding)
    {
        var pricing = new PricingOptions();
        if (chat is not null)
        {
            pricing.Models[Chat] = chat;
        }

        if (embedding is not null)
        {
            pricing.Models[Embedding] = embedding;
        }

        return new CostEstimator(pricing, Chat, Embedding);
    }
}
