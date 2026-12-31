using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Usage;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace FreightPolicyAgent.Tests;

internal static class TestData
{
    public static string RootPath => Path.Combine(AppContext.BaseDirectory, "data");

    public static string PoliciesPath => Path.Combine(RootPath, "policies");
}

internal static class TestPricing
{
    public const string ChatDeployment = "gpt-5-mini";
    public const string EmbeddingDeployment = "text-embedding-3-small";

    /// <summary>Round numbers, so the expected costs can be checked by hand.</summary>
    public static CostEstimator Estimator { get; } = new(
        new PricingOptions
        {
            Models =
            {
                [ChatDeployment] = new ModelPrice { InputPerMillion = 1m, CachedInputPerMillion = 0.1m, OutputPerMillion = 10m },
                [EmbeddingDeployment] = new ModelPrice { InputPerMillion = 0.5m },
            },
        },
        ChatDeployment,
        EmbeddingDeployment);
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

internal sealed class FakeRetriever(IReadOnlyList<PolicyPassage> passages) : IPolicyRetriever
{
    public const int EmbeddingTokensPerSearch = 7;

    public List<string> Queries { get; } = [];

    public Task<PolicySearchResult> SearchAsync(string query, int top = 3, CancellationToken cancellationToken = default)
    {
        Queries.Add(query);
        return Task.FromResult(new PolicySearchResult(passages.Take(top).ToList(), EmbeddingTokensPerSearch));
    }
}

/// <summary>Returns a canned reply and records every chat history it receives. Never calls tools.</summary>
internal sealed class FakeChatCompletion(string reply) : IChatCompletionService
{
    public List<ChatHistory> Histories { get; } = [];

    public IReadOnlyDictionary<string, object?> Attributes { get; } = new Dictionary<string, object?>();

    public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
        ChatHistory chatHistory,
        PromptExecutionSettings? executionSettings = null,
        Kernel? kernel = null,
        CancellationToken cancellationToken = default)
    {
        Histories.Add(chatHistory);
        return Task.FromResult<IReadOnlyList<ChatMessageContent>>([new ChatMessageContent(AuthorRole.Assistant, reply)]);
    }

    public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
        ChatHistory chatHistory,
        PromptExecutionSettings? executionSettings = null,
        Kernel? kernel = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
