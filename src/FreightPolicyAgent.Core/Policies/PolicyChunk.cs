namespace FreightPolicyAgent.Core.Policies;

/// <summary>One "##" section of a policy document: the unit that is embedded, retrieved and cited.</summary>
public sealed record PolicyChunk(
    string Id,
    string PolicyId,
    string PolicyTitle,
    string Section,
    string Content,
    string SourceFile)
{
    /// <summary>How the answer cites this chunk, e.g. "POL-005 / Filing deadline".</summary>
    public string Citation => $"{PolicyId} / {Section}";

    /// <summary>
    /// Text sent to the embedding model. The title and section act as a contextual header,
    /// so a question can match a section even when its body does not repeat those words.
    /// </summary>
    public string EmbeddingText => $"{PolicyTitle} ({PolicyId}) > {Section}\n\n{Content}";
}

public sealed record PolicyPassage(PolicyChunk Chunk, double Score);

/// <summary>Passages plus the tokens spent on embedding the query, so the caller can add them to its turn.</summary>
public sealed record PolicySearchResult(IReadOnlyList<PolicyPassage> Passages, int EmbeddingTokens);

public interface IPolicyRetriever
{
    Task<PolicySearchResult> SearchAsync(string query, int top = 3, CancellationToken cancellationToken = default);
}
