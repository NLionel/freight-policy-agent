using FreightPolicyAgent.Core.Policies;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace FreightPolicyAgent.Tests;

internal static class TestData
{
    public static string RootPath => Path.Combine(AppContext.BaseDirectory, "data");

    public static string PoliciesPath => Path.Combine(RootPath, "policies");
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

internal sealed class FakeRetriever(IReadOnlyList<PolicyPassage> passages) : IPolicyRetriever
{
    public List<string> Queries { get; } = [];

    public Task<IReadOnlyList<PolicyPassage>> SearchAsync(string query, int top = 3, CancellationToken cancellationToken = default)
    {
        Queries.Add(query);
        return Task.FromResult<IReadOnlyList<PolicyPassage>>(passages.Take(top).ToList());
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
