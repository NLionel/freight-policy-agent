using FreightPolicyAgent.Core.Usage;

namespace FreightPolicyAgent.Core.Policies;

/// <summary>A grounded answer: the text, the policy sections it cites and what retrieval returned.</summary>
public sealed record PolicyAnswer(
    string Answer,
    bool Answered,
    IReadOnlyList<PolicyChunk> Citations,
    IReadOnlyList<PolicyPassage> Retrieved,
    string? Model = null)
{
    /// <summary>Tokens of the whole turn, not only of the last model request.</summary>
    public TokenUsage Usage { get; init; } = TokenUsage.None;

    /// <summary>Null when a price is not configured.</summary>
    public decimal? EstimatedCostUsd { get; init; }

    public const string NotFoundMessage =
        "I couldn't find this in Contoso Freight's policies. Please contact customer service for help.";

    public static PolicyAnswer NotFound(IReadOnlyList<PolicyPassage> retrieved, string? model = null) =>
        new(NotFoundMessage, false, [], retrieved, model);
}

public interface IPolicyQuestionAnswerer
{
    Task<PolicyAnswer> AskAsync(string question, CancellationToken cancellationToken = default);
}
