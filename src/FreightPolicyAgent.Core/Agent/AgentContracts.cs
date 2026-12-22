using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Core.Agent;

public enum ChatRole
{
    User,
    Assistant,
}

/// <summary>A previous turn sent back by the client: the API stays stateless.</summary>
public sealed record ChatTurn(ChatRole Role, string Content);

public sealed record ToolCallRecord(string Name, string Arguments, long DurationMs);

public sealed record AgentReply(PolicyAnswer Answer, IReadOnlyList<ToolCallRecord> ToolCalls, bool StepLimitReached);

public interface IFreightAgent
{
    Task<AgentReply> ChatAsync(string message, IReadOnlyList<ChatTurn> history, CancellationToken cancellationToken = default);
}
