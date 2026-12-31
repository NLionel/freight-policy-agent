namespace FreightPolicyAgent.Core.Usage;

/// <summary>
/// Tokens of a whole turn: every model request plus the embeddings of its searches.
/// Cached tokens are part of <see cref="InputTokens"/> and reasoning tokens are part of <see cref="OutputTokens"/>:
/// do not add them again.
/// </summary>
public sealed record TokenUsage(
    int ModelRequests = 0,
    int InputTokens = 0,
    int CachedInputTokens = 0,
    int OutputTokens = 0,
    int ReasoningTokens = 0,
    int EmbeddingTokens = 0)
{
    public static readonly TokenUsage None = new();

    public static TokenUsage operator +(TokenUsage left, TokenUsage right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        return new TokenUsage(
            left.ModelRequests + right.ModelRequests,
            left.InputTokens + right.InputTokens,
            left.CachedInputTokens + right.CachedInputTokens,
            left.OutputTokens + right.OutputTokens,
            left.ReasoningTokens + right.ReasoningTokens,
            left.EmbeddingTokens + right.EmbeddingTokens);
    }
}
