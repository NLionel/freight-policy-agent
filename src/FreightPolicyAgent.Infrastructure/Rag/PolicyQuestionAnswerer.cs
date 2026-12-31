using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Usage;
using FreightPolicyAgent.Infrastructure.AI;
using FreightPolicyAgent.Infrastructure.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.AzureOpenAI;

namespace FreightPolicyAgent.Infrastructure.Rag;

/// <summary>Retrieval-augmented generation: hybrid search -> grounded prompt -> structured answer with citations.</summary>
public sealed class PolicyQuestionAnswerer(
    IPolicyRetriever retriever,
    IChatCompletionService chat,
    CostEstimator costEstimator,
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

        var usage = TokenUsage.None;
        using var turn = new TurnScope(TurnScope.Ask, costEstimator, () => usage);
        try
        {
            var search = await retriever.SearchAsync(question, PassagesToRetrieve, cancellationToken);
            var passages = search.Passages;
            usage += new TokenUsage(EmbeddingTokens: search.EmbeddingTokens);
            logger.LogInformation("Retrieved {Ids}", string.Join(", ", passages.Select(p => p.Chunk.Id)));

            if (passages.Count == 0)
            {
                // Nothing to ground on: do not call the model
                turn.Complete("not_answered");
                return WithUsage(PolicyAnswer.NotFound(passages), usage);
            }

            var history = new ChatHistory(PolicyPrompts.System);
            history.AddUserMessage(PolicyPrompts.BuildUserMessage(question, passages));

            var reply = await chat.GetChatMessageContentAsync(history, ExecutionSettings, cancellationToken: cancellationToken);
            usage += ChatUsage.Sum([reply]);

            var parsed = PolicyAnswerParser.Parse(reply.Content, passages, reply.ModelId);

            if (parsed.InvalidOutput)
            {
                logger.LogWarning("The model returned an invalid answer payload");
            }

            if (parsed.DroppedCitations.Count > 0)
            {
                // Count only: the dropped ids are text written by the model
                logger.LogWarning("Dropped {Count} citations to excerpts that were not retrieved", parsed.DroppedCitations.Count);
            }

            if (parsed.Answer is { Answered: true, Citations.Count: 0 })
            {
                logger.LogWarning("Answer marked as answered but without citations");
            }

            turn.Complete(parsed.InvalidOutput ? "invalid_output" : parsed.Answer.Answered ? "answered" : "not_answered");
            return WithUsage(parsed.Answer, usage);
        }
        catch (Exception ex)
        {
            turn.Fail(ex);
            throw;
        }
    }

    private PolicyAnswer WithUsage(PolicyAnswer answer, TokenUsage usage) =>
        answer with { Usage = usage, EstimatedCostUsd = costEstimator.Estimate(usage) };
}
