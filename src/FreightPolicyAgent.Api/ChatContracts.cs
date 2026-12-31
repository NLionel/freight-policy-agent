using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Usage;

namespace FreightPolicyAgent.Api;

public sealed record ChatTurnDto(string Role, string Content);

public sealed record ChatRequest(string Message, IReadOnlyList<ChatTurnDto>? History)
{
    public const int MaxMessageLength = 2000;
    public const int MaxHistoryTurns = 20;

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(Message) || Message.Length > MaxMessageLength)
        {
            errors["message"] = [$"Required, up to {MaxMessageLength} characters."];
        }

        var history = History ?? [];
        if (history.Count > MaxHistoryTurns)
        {
            errors["history"] = [$"Up to {MaxHistoryTurns} previous turns."];
        }
        else if (history.Any(t => ParseRole(t.Role) is null || string.IsNullOrWhiteSpace(t.Content) || t.Content.Length > MaxMessageLength))
        {
            errors["history"] = [$"Each turn needs role 'user' or 'assistant' and content up to {MaxMessageLength} characters."];
        }

        return errors;
    }

    public IReadOnlyList<ChatTurn> ToTurns() =>
        (History ?? []).Select(t => new ChatTurn(ParseRole(t.Role)!.Value, t.Content)).ToList();

    private static ChatRole? ParseRole(string? role) => role?.Trim().ToLowerInvariant() switch
    {
        "user" => ChatRole.User,
        "assistant" => ChatRole.Assistant,
        _ => null,
    };
}

public sealed record ToolCallDto(string Name, string Arguments, long DurationMs);

public sealed record ChatResponse(
    string Answer,
    bool Answered,
    IReadOnlyList<CitationDto> Citations,
    IReadOnlyList<ToolCallDto> ToolCalls,
    bool StepLimitReached,
    string? Model,
    TokenUsage Usage,
    decimal? EstimatedCostUsd)
{
    public static ChatResponse From(AgentReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var answer = reply.Answer;

        return new ChatResponse(
            answer.Answer,
            answer.Answered,
            answer.Citations.Select(c => new CitationDto(c.Id, c.PolicyId, c.Section, c.SourceFile)).ToList(),
            reply.ToolCalls.Select(t => new ToolCallDto(t.Name, t.Arguments, t.DurationMs)).ToList(),
            reply.StepLimitReached,
            answer.Model,
            answer.Usage,
            answer.EstimatedCostUsd);
    }
}
