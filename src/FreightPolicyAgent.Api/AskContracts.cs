using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Usage;

namespace FreightPolicyAgent.Api;

public sealed record AskRequest(string Question)
{
    public const int MaxQuestionLength = 1000;
}

public sealed record CitationDto(string Id, string PolicyId, string Section, string Source);

public sealed record RetrievedDto(string Id, double Score);

public sealed record AskResponse(
    string Answer,
    bool Answered,
    IReadOnlyList<CitationDto> Citations,
    IReadOnlyList<RetrievedDto> Retrieved,
    string? Model,
    TokenUsage Usage,
    decimal? EstimatedCostUsd)
{
    public static AskResponse From(PolicyAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return new AskResponse(
            answer.Answer,
            answer.Answered,
            answer.Citations.Select(c => new CitationDto(c.Id, c.PolicyId, c.Section, c.SourceFile)).ToList(),
            answer.Retrieved.Select(p => new RetrievedDto(p.Chunk.Id, p.Score)).ToList(),
            answer.Model,
            answer.Usage,
            answer.EstimatedCostUsd);
    }
}
