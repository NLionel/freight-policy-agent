// Function calling, filters and ResponseFormat may be flagged as experimental depending on the Semantic Kernel version
#pragma warning disable SKEXP0001, SKEXP0010

using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Core.Tracking;
using FreightPolicyAgent.Core.Usage;
using FreightPolicyAgent.Infrastructure.AI;
using FreightPolicyAgent.Infrastructure.Rag;
using FreightPolicyAgent.Infrastructure.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;

namespace FreightPolicyAgent.Infrastructure.Agent;

/// <summary>
/// Tool-calling agent: the model decides which tools to call and in what order (automatic function calling),
/// and returns a structured answer whose citations are checked against the excerpts it actually retrieved.
/// </summary>
public sealed class FreightAgent(
    Kernel kernel,
    RateCalculator rateCalculator,
    IShipmentRepository shipments,
    IPolicyRetriever retriever,
    TimeProvider timeProvider,
    CostEstimator costEstimator,
    ILogger<FreightAgent> logger) : IFreightAgent
{
    /// <summary>Model round trips per turn (each one may call several tools). Caps loops, latency and cost.</summary>
    public const int MaxModelRequests = 6;

    private static readonly AzureOpenAIPromptExecutionSettings ExecutionSettings = new()
    {
        FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(),
        ResponseFormat = typeof(AnswerPayload),
        ReasoningEffort = "low",
    };

    public async Task<AgentReply> ChatAsync(string message, IReadOnlyList<ChatTurn> history, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(history);

        // One kernel per turn: the plugin and the filter write to this turn's trace only
        var trace = new AgentTurnTrace();
        var turnKernel = kernel.Clone();
        turnKernel.Plugins.AddFromObject(new FreightTools(rateCalculator, shipments, retriever, trace), FreightTools.PluginName);
        turnKernel.AutoFunctionInvocationFilters.Add(new ToolCallFilter(trace, MaxModelRequests, logger));

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var chatHistory = new ChatHistory(AgentPrompts.System(today));
        foreach (var previous in history)
        {
            if (previous.Role == ChatRole.Assistant)
            {
                chatHistory.AddAssistantMessage(previous.Content);
            }
            else
            {
                chatHistory.AddUserMessage(previous.Content);
            }
        }

        chatHistory.AddUserMessage(message);

        // Semantic Kernel appends the intermediate messages of the turn after this point
        var turnStart = chatHistory.Count;
        ChatMessageContent? reply = null;

        TokenUsage ReadUsage() =>
            ChatUsage.Sum(chatHistory.Skip(turnStart).Concat(reply is null ? [] : [reply]))
            + new TokenUsage(EmbeddingTokens: trace.EmbeddingTokens);

        using var turn = new TurnScope(TurnScope.Chat, costEstimator, ReadUsage);
        try
        {
            var chat = turnKernel.GetRequiredService<IChatCompletionService>();
            reply = await chat.GetChatMessageContentAsync(chatHistory, ExecutionSettings, turnKernel, cancellationToken);

            var (answer, outcome) = BuildAnswer(reply, trace);
            var toolCalls = trace.ToolCalls;
            logger.LogInformation("Agent turn: {Count} tool calls ({Tools})", toolCalls.Count, string.Join(", ", toolCalls.Select(c => c.Name)));

            turn.SetTag("freight.tool_calls", toolCalls.Count);
            turn.Complete(outcome);

            var usage = ReadUsage();
            return new AgentReply(
                answer with { Usage = usage, EstimatedCostUsd = costEstimator.Estimate(usage) },
                toolCalls,
                trace.StepLimitReached);
        }
        catch (Exception ex)
        {
            turn.Fail(ex);
            throw;
        }
    }

    private (PolicyAnswer Answer, string Outcome) BuildAnswer(ChatMessageContent reply, AgentTurnTrace trace)
    {
        if (trace.StepLimitReached)
        {
            logger.LogWarning("Agent stopped after {Max} model requests", MaxModelRequests);
            return (new PolicyAnswer(AgentPrompts.StepLimitMessage, false, [], trace.Passages, reply.ModelId), "step_limit");
        }

        var parsed = PolicyAnswerParser.Parse(reply.Content, trace.Passages, reply.ModelId);
        if (parsed.InvalidOutput)
        {
            logger.LogWarning("The model returned an invalid answer payload");
            return (new PolicyAnswer(AgentPrompts.FallbackMessage, false, [], trace.Passages, reply.ModelId), "invalid_output");
        }

        if (parsed.DroppedCitations.Count > 0)
        {
            // Count only: the dropped ids are text written by the model
            logger.LogWarning("Dropped {Count} citations to excerpts that were not retrieved", parsed.DroppedCitations.Count);
        }

        return (parsed.Answer, parsed.Answer.Answered ? "answered" : "not_answered");
    }
}
