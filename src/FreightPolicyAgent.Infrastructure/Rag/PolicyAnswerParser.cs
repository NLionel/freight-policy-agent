using System.Text.Json;
using System.Text.Json.Serialization;
using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Infrastructure.Rag;

/// <summary>Shape the model must return (enforced with structured outputs / JSON schema).</summary>
public sealed class AnswerPayload
{
    [JsonPropertyName("answer")]
    public string Answer { get; set; } = string.Empty;

    [JsonPropertyName("answered")]
    public bool Answered { get; set; }

    [JsonPropertyName("citations")]
    public string[] Citations { get; set; } = [];
}

public sealed record ParsedAnswer(PolicyAnswer Answer, IReadOnlyList<string> DroppedCitations, bool InvalidOutput);

/// <summary>
/// Guardrail between the model and the caller: only excerpts that were actually retrieved can be cited.
/// A citation to anything else is dropped and reported, because it would point the user to a source the model never saw.
/// </summary>
public static class PolicyAnswerParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ParsedAnswer Parse(
        string? modelOutput,
        IReadOnlyList<PolicyPassage> retrieved,
        string? model = null,
        TokenUsage? usage = null)
    {
        ArgumentNullException.ThrowIfNull(retrieved);

        AnswerPayload? payload = null;
        if (!string.IsNullOrWhiteSpace(modelOutput))
        {
            try
            {
                payload = JsonSerializer.Deserialize<AnswerPayload>(modelOutput, JsonOptions);
            }
            catch (JsonException)
            {
                payload = null;
            }
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.Answer))
        {
            return new ParsedAnswer(PolicyAnswer.NotFound(retrieved, model, usage), [], InvalidOutput: true);
        }

        var byId = retrieved
            .Select(p => p.Chunk)
            .DistinctBy(c => c.Id)
            .ToDictionary(c => c.Id, StringComparer.Ordinal);

        var cited = payload.Citations.Distinct(StringComparer.Ordinal).ToList();
        var citations = cited.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        var dropped = cited.Where(id => !byId.ContainsKey(id)).ToList();

        var answer = new PolicyAnswer(payload.Answer.Trim(), payload.Answered, citations, retrieved, model, usage);
        return new ParsedAnswer(answer, dropped, InvalidOutput: false);
    }
}
