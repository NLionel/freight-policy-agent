using System.Diagnostics;
using System.Diagnostics.Metrics;
using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Infrastructure.Telemetry;

/// <summary>
/// Spans and metrics of the app, on top of the ones Semantic Kernel emits for model and tool calls.
/// Rule: no questions, answers, prompts, search queries, tool arguments or exception messages. Only ids, counts and types.
/// </summary>
public static class FreightTelemetry
{
    public const string SourceName = "FreightPolicyAgent";

    internal static readonly ActivitySource Source = new(SourceName);

    private static readonly Meter Meter = new(SourceName);

    internal static readonly Histogram<double> TurnDuration = Meter.CreateHistogram<double>(
        "freight.turn.duration", "s", "Duration of a whole /ask or /chat turn");

    // Only additive types (input, output, embedding), so that summing the series gives the real total
    internal static readonly Counter<long> Tokens = Meter.CreateCounter<long>(
        "freight.turn.tokens", "{token}", "Tokens used, by type");

    internal static readonly Counter<double> Cost = Meter.CreateCounter<double>(
        "freight.turn.cost", "{USD}", "Estimated cost at list prices");

    internal static Activity? StartRetrieval(int top)
    {
        var activity = Source.StartActivity("freight.retrieval");
        activity?.SetTag("freight.retrieval.top", top);
        return activity;
    }

    internal static void SetRetrievalResult(this Activity? activity, PolicySearchResult result)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("freight.retrieval.count", result.Passages.Count);
        activity.SetTag("freight.retrieval.section_ids", result.Passages.Select(p => p.Chunk.Id).ToArray());
        activity.SetTag("freight.retrieval.scores", result.Passages.Select(p => p.Score).ToArray());
    }

    internal static Activity? StartEmbeddings(string deployment)
    {
        var activity = Source.StartActivity($"embeddings {deployment}", ActivityKind.Client);
        activity?.SetTag("gen_ai.operation.name", "embeddings");
        activity?.SetTag("gen_ai.request.model", deployment);
        return activity;
    }

    /// <summary>Records the exception type. The message is left out on purpose: it can quote user content.</summary>
    internal static void SetError(this Activity? activity, Exception exception)
    {
        activity?.SetTag("error.type", exception.GetType().FullName);
        activity?.SetStatus(ActivityStatusCode.Error);
    }
}
