// Function calling, filters and ResponseFormat may be flagged as experimental depending on the Semantic Kernel version
#pragma warning disable SKEXP0001, SKEXP0010

using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Core.Tracking;
using FreightPolicyAgent.Infrastructure.Rag;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;
// Alias: OpenAI.Chat also defines a ChatMessageContent type, which would clash with Semantic Kernel's
using ChatTokenUsage = OpenAI.Chat.ChatTokenUsage;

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
        turnKernel.AutoFunctionInvocationFilters.Add(new ToolCallFilter(trace, MaxModelRequests));

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var chatHistory = new ChatHistory(AgentPrompts.System(today));
        foreach (var turn in history)
        {
            if (turn.Role == ChatRole.Assistant)
            {
                chatHistory.AddAssistantMessage(turn.Content);
            }
            else
            {
                chatHistory.AddUserMessage(turn.Content);
            }
        }

        chatHistory.AddUserMessage(message);

        var chat = turnKernel.GetRequiredService<IChatCompletionService>();
        var reply = await chat.GetChatMessageContentAsync(chatHistory, ExecutionSettings, turnKernel, cancellationToken);

        var toolCalls = trace.ToolCalls;
        logger.LogInformation("Agent turn: {Count} tool calls ({Tools})", toolCalls.Count, toolCalls.Select(c => c.Name));

        var usage = ReadUsage(reply);
        if (trace.StepLimitReached)
        {
            logger.LogWarning("Agent stopped after {Max} model requests", MaxModelRequests);
            return new AgentReply(
                new PolicyAnswer(AgentPrompts.StepLimitMessage, false, [], trace.Passages, reply.ModelId, usage),
                toolCalls,
                StepLimitReached: true);
        }

        var parsed = PolicyAnswerParser.Parse(reply.Content, trace.Passages, reply.ModelId, usage);
        if (parsed.InvalidOutput)
        {
            logger.LogWarning("The model returned an invalid answer payload");
            return new AgentReply(
                new PolicyAnswer(AgentPrompts.FallbackMessage, false, [], trace.Passages, reply.ModelId, usage),
                toolCalls,
                StepLimitReached: false);
        }

        if (parsed.DroppedCitations.Count > 0)
        {
            logger.LogWarning("Dropped citations to excerpts that were not retrieved: {Ids}", parsed.DroppedCitations);
        }

        return new AgentReply(parsed.Answer, toolCalls, StepLimitReached: false);
    }

    // Usage of the last model request only; step 7 adds up every request of the turn with telemetry
    private static TokenUsage? ReadUsage(ChatMessageContent reply) =>
        reply.Metadata is not null && reply.Metadata.TryGetValue("Usage", out var value) && value is ChatTokenUsage usage
            ? new TokenUsage(usage.InputTokenCount, usage.OutputTokenCount, usage.OutputTokenDetails?.ReasoningTokenCount ?? 0)
            : null;
}
