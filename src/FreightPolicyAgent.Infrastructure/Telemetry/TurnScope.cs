using System.Diagnostics;
using FreightPolicyAgent.Core.Usage;

namespace FreightPolicyAgent.Infrastructure.Telemetry;

/// <summary>
/// One /ask or /chat turn: the parent span of its searches, model calls and tools, and the turn metrics.
/// Usage is recorded when the scope ends, so a turn that fails halfway still reports the tokens it spent.
/// </summary>
internal sealed class TurnScope(string operation, CostEstimator costEstimator, Func<TokenUsage> readUsage) : IDisposable
{
    public const string Ask = "ask";
    public const string Chat = "chat";

    private readonly Activity? _activity = FreightTelemetry.Source.StartActivity($"freight.{operation}");
    private readonly long _startedAt = Stopwatch.GetTimestamp();
    private string _outcome = "error";

    public void Complete(string outcome) => _outcome = outcome;

    public void Fail(Exception exception) => _activity.SetError(exception);

    public void SetTag(string name, object? value) => _activity?.SetTag(name, value);

    public void Dispose()
    {
        var usage = readUsage();
        var cost = costEstimator.Estimate(usage);

        _activity?.SetTag("freight.outcome", _outcome);
        _activity?.SetTag("freight.usage.model_requests", usage.ModelRequests);
        _activity?.SetTag("freight.usage.input_tokens", usage.InputTokens);
        _activity?.SetTag("freight.usage.cached_input_tokens", usage.CachedInputTokens);
        _activity?.SetTag("freight.usage.output_tokens", usage.OutputTokens);
        _activity?.SetTag("freight.usage.reasoning_tokens", usage.ReasoningTokens);
        _activity?.SetTag("freight.usage.embedding_tokens", usage.EmbeddingTokens);

        var operationTag = new KeyValuePair<string, object?>("freight.operation", operation);
        if (cost is { } amount)
        {
            _activity?.SetTag("freight.cost_usd", (double)amount);
            FreightTelemetry.Cost.Add((double)amount, operationTag);
        }

        AddTokens("input", usage.InputTokens);
        AddTokens("output", usage.OutputTokens);
        AddTokens("embedding", usage.EmbeddingTokens);
        FreightTelemetry.TurnDuration.Record(
            Stopwatch.GetElapsedTime(_startedAt).TotalSeconds, operationTag, new("freight.outcome", _outcome));

        _activity?.Dispose();

        void AddTokens(string type, int count) =>
            FreightTelemetry.Tokens.Add(count, operationTag, new("freight.token_type", type));
    }
}
