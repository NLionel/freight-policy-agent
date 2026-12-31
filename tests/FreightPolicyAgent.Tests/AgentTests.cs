using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Infrastructure.Agent;
using FreightPolicyAgent.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace FreightPolicyAgent.Tests;

public class AgentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);

    private static readonly PolicyPassage FilingDeadline = new(
        new PolicyChunk("POL-005-filing-deadline", "POL-005", "Claims and Liability", "Filing deadline", "Within 9 months.", "POL-005.md"),
        0.03);

    private static FreightTools Tools(AgentTurnTrace trace, FakeRetriever? retriever = null) => new(
        new RateCalculator(TmsDataLoader.LoadRateTable(TestData.RootPath), new FixedTimeProvider(Now)),
        new JsonShipmentRepository(TmsDataLoader.LoadShipments(TestData.RootPath)),
        retriever ?? new FakeRetriever([FilingDeadline]),
        trace);

    [Fact]
    public void Quote_tool_returns_total_and_transit()
    {
        var result = Tools(new AgentTurnTrace()).GetQuote("75201", "30303", 1850m, 70m, 3);

        Assert.True(result.Success);
        Assert.Equal(932.72m, result.Total);
        Assert.Equal("3-4", result.TransitBusinessDays);
    }

    [Fact]
    public void Quote_tool_explains_rejections()
    {
        var result = Tools(new AgentTurnTrace()).GetQuote("98108", "97218", 300m, 150m, 1, ServiceLevel.Guaranteed, ["HAZMAT"]);

        Assert.False(result.Success);
        Assert.Contains("POL-004", result.RejectionReason);
    }

    [Fact]
    public async Task Track_tool_returns_status_as_text()
    {
        var result = await Tools(new AgentTurnTrace()).TrackShipmentAsync("CF-1004");

        Assert.True(result.Found);
        Assert.Equal("Delivered", result.Status);
        Assert.Equal(new DateOnly(2026, 12, 15), DateOnly.FromDateTime(result.DeliveredAt!.Value.Date));
    }

    [Fact]
    public async Task Track_tool_reports_unknown_pro_numbers()
    {
        var result = await Tools(new AgentTurnTrace()).TrackShipmentAsync("CF-9999");

        Assert.False(result.Found);
    }

    [Fact]
    public async Task Search_tool_records_excerpts_for_citation_checks()
    {
        var trace = new AgentTurnTrace();

        var excerpts = await Tools(trace).SearchPoliciesAsync("claim filing deadline");

        Assert.Equal("POL-005-filing-deadline", Assert.Single(excerpts).Id);
        Assert.Equal("POL-005-filing-deadline", Assert.Single(trace.Passages).Chunk.Id);
    }

    [Fact]
    public async Task Agent_sends_date_history_and_tools_and_returns_the_parsed_answer()
    {
        var chat = new FakeChatCompletion("""{ "answer": "CF-1002 is in Omaha.", "answered": true, "citations": [] }""");
        var agent = CreateAgent(chat);
        var history = new List<ChatTurn>
        {
            new(ChatRole.User, "Hi"),
            new(ChatRole.Assistant, "Hello! How can I help?"),
        };

        var reply = await agent.ChatAsync("Where is CF-1002?", history);

        Assert.True(reply.Answer.Answered);
        Assert.Equal("CF-1002 is in Omaha.", reply.Answer.Answer);
        Assert.False(reply.StepLimitReached);

        var sent = Assert.Single(chat.Histories);
        Assert.Contains("Today is 2026-12-22", sent[0].Content);
        Assert.Equal(
            new[] { AuthorRole.System, AuthorRole.User, AuthorRole.Assistant, AuthorRole.User },
            sent.Select(m => m.Role).ToArray());
    }

    [Fact]
    public async Task Invalid_model_output_returns_a_safe_message()
    {
        var agent = CreateAgent(new FakeChatCompletion("not json"));

        var reply = await agent.ChatAsync("Where is CF-1002?", []);

        Assert.False(reply.Answer.Answered);
        Assert.Equal(AgentPrompts.FallbackMessage, reply.Answer.Answer);
    }

    private static FreightAgent CreateAgent(IChatCompletionService chat)
    {
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton(chat);
        var time = new FixedTimeProvider(Now);

        return new FreightAgent(
            builder.Build(),
            new RateCalculator(TmsDataLoader.LoadRateTable(TestData.RootPath), time),
            new JsonShipmentRepository(TmsDataLoader.LoadShipments(TestData.RootPath)),
            new FakeRetriever([FilingDeadline]),
            time,
            TestPricing.Estimator,
            NullLogger<FreightAgent>.Instance);
    }
}
