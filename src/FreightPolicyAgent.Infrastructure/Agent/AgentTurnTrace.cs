using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Infrastructure.Agent;

/// <summary>What happened during one agent turn: tool calls, policy excerpts the model saw, and whether the step limit stopped it.</summary>
public sealed class AgentTurnTrace
{
    private readonly Lock _lock = new();
    private readonly List<PolicyPassage> _passages = [];
    private readonly List<ToolCallRecord> _toolCalls = [];

    public bool StepLimitReached { get; private set; }

    public IReadOnlyList<PolicyPassage> Passages
    {
        get
        {
            lock (_lock)
            {
                return _passages.DistinctBy(p => p.Chunk.Id).ToList();
            }
        }
    }

    public IReadOnlyList<ToolCallRecord> ToolCalls
    {
        get
        {
            lock (_lock)
            {
                return [.. _toolCalls];
            }
        }
    }

    public void AddPassages(IEnumerable<PolicyPassage> passages)
    {
        lock (_lock)
        {
            _passages.AddRange(passages);
        }
    }

    public void AddToolCall(ToolCallRecord call)
    {
        lock (_lock)
        {
            _toolCalls.Add(call);
        }
    }

    public void MarkStepLimitReached() => StepLimitReached = true;
}
