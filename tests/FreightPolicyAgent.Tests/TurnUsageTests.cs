using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Usage;
using FreightPolicyAgent.Infrastructure.Agent;

namespace FreightPolicyAgent.Tests;

public class TurnUsageTests
{
    private static readonly PolicyPassage FilingDeadline = new(
        new PolicyChunk("POL-005-filing-deadline", "POL-005", "Claims and Liability", "Filing deadline", "Within 9 months.", "POL-005.md"),
        0.03);

    [Fact]
    public async Task Agent_usage_covers_every_model_request_and_every_search()
    {
        // Request 1 asks for two tools at once, request 2 for one more, request 3 answers
        var azure = new ScriptedAzureOpenAI(
            ScriptedAzureOpenAI.ToolCalls(1000, 0, 100, 64, ("track_shipment", """{"proNumber":"CF-1004"}"""), ("search_policies", """{"query":"claims filing deadline"}""")),
            ScriptedAzureOpenAI.ToolCalls(1500, 1000, 50, 0, ("search_policies", """{"query":"claims required documents"}""")),
            ScriptedAzureOpenAI.Answer("By September 15, 2027.", 2000, 1400, 200, 128, "POL-005-filing-deadline"));

        var reply = await azure.CreateAgent(new FakeRetriever([FilingDeadline])).ChatAsync("Until when can I claim for CF-1004?", []);

        Assert.True(reply.Answer.Answered);
        Assert.Equal(3, azure.Requests);
        Assert.Equal(3, reply.ToolCalls.Count);
        Assert.Equal(
            new TokenUsage(ModelRequests: 3, InputTokens: 4500, CachedInputTokens: 2400, OutputTokens: 350, ReasoningTokens: 192, EmbeddingTokens: 14),
            reply.Answer.Usage);

        // 2,100 x 1.00 + 2,400 x 0.10 + 350 x 10.00 + 14 x 0.50 = 5,847 per million
        Assert.Equal(0.005847m, reply.Answer.EstimatedCostUsd);
    }

    [Fact]
    public async Task Previous_turns_are_not_counted_again()
    {
        var azure = new ScriptedAzureOpenAI(ScriptedAzureOpenAI.Answer("Hello.", 300, 0, 20, 0));

        var reply = await azure.CreateAgent(new FakeRetriever([])).ChatAsync(
            "Hi again", [new(Core.Agent.ChatRole.User, "Hi"), new(Core.Agent.ChatRole.Assistant, "Hello!")]);

        Assert.Equal(new TokenUsage(ModelRequests: 1, InputTokens: 300, OutputTokens: 20), reply.Answer.Usage);
    }

    [Fact]
    public async Task Step_limit_stops_at_the_configured_number_of_model_requests()
    {
        var azure = new ScriptedAzureOpenAI(ScriptedAzureOpenAI.ToolCalls(100, 0, 10, 0, ("track_shipment", """{"proNumber":"CF-1002"}""")));

        var reply = await azure.CreateAgent(new FakeRetriever([])).ChatAsync("Where is CF-1002?", []);

        Assert.True(reply.StepLimitReached);
        Assert.Equal(AgentPrompts.StepLimitMessage, reply.Answer.Answer);
        Assert.Equal(FreightAgent.MaxModelRequests, azure.Requests);

        // The tools asked by the last request do not run, but its tokens were spent
        Assert.Equal(FreightAgent.MaxModelRequests - 1, reply.ToolCalls.Count);
        Assert.Equal(FreightAgent.MaxModelRequests, reply.Answer.Usage.ModelRequests);
        Assert.Equal(600, reply.Answer.Usage.InputTokens);
    }

    [Fact]
    public async Task An_answer_on_the_last_allowed_request_is_returned()
    {
        var track = ScriptedAzureOpenAI.ToolCalls(100, 0, 10, 0, ("track_shipment", """{"proNumber":"CF-1002"}"""));
        var script = Enumerable.Repeat(track, FreightAgent.MaxModelRequests - 1).Append(ScriptedAzureOpenAI.Answer("In Omaha.", 100, 0, 10, 0));

        var reply = await new ScriptedAzureOpenAI([.. script]).CreateAgent(new FakeRetriever([])).ChatAsync("Where is CF-1002?", []);

        Assert.False(reply.StepLimitReached);
        Assert.Equal("In Omaha.", reply.Answer.Answer);
    }
}
