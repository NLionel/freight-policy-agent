using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Infrastructure.AI;
using FreightPolicyAgent.Infrastructure.Telemetry;

namespace FreightPolicyAgent.Infrastructure.Search;

/// <summary>
/// Hybrid retrieval: the same query runs as keyword search (BM25) and as vector search (HNSW),
/// and Azure AI Search merges both rankings with Reciprocal Rank Fusion (RRF).
/// Keywords catch exact terms ("LIFTGATE_DELIVERY", "class 77.5"); vectors catch paraphrases ("my pallet arrived crushed").
/// </summary>
public sealed class AzureSearchPolicyRetriever(SearchClient searchClient, ITextEmbedder embedder) : IPolicyRetriever
{
    private const int VectorCandidates = 10;

    public async Task<PolicySearchResult> SearchAsync(string query, int top = 3, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(top, 1);

        using var activity = FreightTelemetry.StartRetrieval(top);
        try
        {
            var result = await SearchCoreAsync(query, top, cancellationToken);
            activity.SetRetrievalResult(result);
            return result;
        }
        catch (Exception ex)
        {
            activity.SetError(ex);
            throw;
        }
    }

    private async Task<PolicySearchResult> SearchCoreAsync(string query, int top, CancellationToken cancellationToken)
    {
        var embedding = await embedder.EmbedAsync([query], cancellationToken);

        var options = new SearchOptions
        {
            Size = top,
            VectorSearch = new VectorSearchOptions
            {
                Queries =
                {
                    new VectorizedQuery(embedding.Vectors[0])
                    {
                        KNearestNeighborsCount = Math.Max(VectorCandidates, top),
                        Fields = { PolicyIndexDocument.ContentVectorField },
                    },
                },
            },
        };

        foreach (var field in PolicyIndexDocument.RetrievableFields)
        {
            options.Select.Add(field);
        }

        var response = await searchClient.SearchAsync<PolicyIndexDocument>(query, options, cancellationToken);

        var passages = new List<PolicyPassage>();
        await foreach (var result in response.Value.GetResultsAsync())
        {
            passages.Add(new PolicyPassage(result.Document.ToChunk(), result.Score ?? 0));
        }

        return new PolicySearchResult(passages, embedding.InputTokens);
    }
}
