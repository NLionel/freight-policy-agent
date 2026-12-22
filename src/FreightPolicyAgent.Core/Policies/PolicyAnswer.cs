namespace FreightPolicyAgent.Core.Policies;

public sealed record TokenUsage(int InputTokens, int OutputTokens, int ReasoningTokens);

/// <summary>A grounded answer: the text, the policy sections it cites and what retrieval returned.</summary>
public sealed record PolicyAnswer(
    string Answer,
    bool Answered,
    IReadOnlyList<PolicyChunk> Citations,
    IReadOnlyList<PolicyPassage> Retrieved,
    string? Model = null,
    TokenUsage? Usage = null)
{
    public const string NotFoundMessage =
        "I couldn't find this in Contoso Freight's policies. Please contact customer service for help.";

    public static PolicyAnswer NotFound(IReadOnlyList<PolicyPassage> retrieved, string? model = null, TokenUsage? usage = null) =>
        new(NotFoundMessage, false, [], retrieved, model, usage);
}

public interface IPolicyQuestionAnswerer
{
    Task<PolicyAnswer> AskAsync(string question, CancellationToken cancellationToken = default);
}
