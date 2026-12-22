using FreightPolicyAgent.Core.Policies;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;
// Alias: OpenAI.Chat also defines a ChatMessageContent type, which would clash with Semantic Kernel's
using ChatTokenUsage = OpenAI.Chat.ChatTokenUsage;

namespace FreightPolicyAgent.Infrastructure.Rag;

/// <summary>Retrieval-augmented generation: hybrid search -> grounded prompt -> structured answer with citations.</summary>
public sealed class PolicyQuestionAnswerer(
    IPolicyRetriever retriever,
    IChatCompletionService chat,
    ILogger<PolicyQuestionAnswerer> logger) : IPolicyQuestionAnswerer
{
    /// <summary>Sections are short (~80 tokens), so 5 adds little cost and covers queries where keywords pull in near misses.</summary>
    public const int PassagesToRetrieve = 5;

#pragma warning disable SKEXP0010 // ResponseFormat from a .NET type may be flagged as experimental depending on the SK version
    private static readonly AzureOpenAIPromptExecutionSettings ExecutionSettings = new()
    {
        // Structured outputs: the service enforces the JSON schema generated from AnswerPayload
        ResponseFormat = typeof(AnswerPayload),
        // gpt-5-mini is a reasoning model: no temperature; low effort is enough for grounded Q&A and cuts latency and cost
        ReasoningEffort = "low",
    };
#pragma warning restore SKEXP0010

    public async Task<PolicyAnswer> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);

        var passages = await retriever.SearchAsync(question, PassagesToRetrieve, cancellationToken);
        logger.LogInformation("Retrieved {Ids}", passages.Select(p => p.Chunk.Id));

        if (passages.Count == 0)
        {
            // Nothing to ground on: do not call the model
            return PolicyAnswer.NotFound(passages);
        }

        var history = new ChatHistory(PolicyPrompts.System);
        history.AddUserMessage(PolicyPrompts.BuildUserMessage(question, passages));

        var reply = await chat.GetChatMessageContentAsync(history, ExecutionSettings, cancellationToken: cancellationToken);

        var parsed = PolicyAnswerParser.Parse(reply.Content, passages, reply.ModelId, ReadUsage(reply));

        if (parsed.InvalidOutput)
        {
            logger.LogWarning("The model returned an invalid answer payload");
        }

        if (parsed.DroppedCitations.Count > 0)
        {
            logger.LogWarning("Dropped citations to excerpts that were not retrieved: {Ids}", parsed.DroppedCitations);
        }

        if (parsed.Answer is { Answered: true, Citations.Count: 0 })
        {
            logger.LogWarning("Answer marked as answered but without citations");
        }

        return parsed.Answer;
    }

    private static TokenUsage? ReadUsage(ChatMessageContent reply) =>
        reply.Metadata is not null && reply.Metadata.TryGetValue("Usage", out var value) && value is ChatTokenUsage usage
            ? new TokenUsage(usage.InputTokenCount, usage.OutputTokenCount, usage.OutputTokenDetails?.ReasoningTokenCount ?? 0)
            : null;
}
