using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Infrastructure.AI;
using FreightPolicyAgent.Infrastructure.Search;
using Microsoft.Extensions.Logging;

namespace FreightPolicyAgent.Infrastructure.Ingestion;

public sealed record IngestionReport(int Documents, int Chunks, int EmbeddingTokens);

/// <summary>Markdown policies -> section chunks -> embeddings -> Azure AI Search index. Safe to run again.</summary>
public sealed class PolicyIngestionService(
    SearchIndexClient indexClient,
    SearchClient searchClient,
    ITextEmbedder embedder,
    AzureAIOptions options,
    ILogger<PolicyIngestionService> logger)
{
    private const int EmbeddingBatchSize = 16;

    public async Task<IngestionReport> RunAsync(string policiesPath, bool recreateIndex, CancellationToken cancellationToken = default)
    {
        var files = Directory.Exists(policiesPath)
            ? Directory.GetFiles(policiesPath, "*.md").Order(StringComparer.Ordinal).ToArray()
            : [];

        if (files.Length == 0)
        {
            throw new InvalidOperationException($"No policy documents (*.md) found in {policiesPath}.");
        }

        var chunks = files
            .SelectMany(file => MarkdownPolicyChunker.Chunk(Path.GetFileName(file), File.ReadAllText(file)))
            .ToList();
        logger.LogInformation("Read {Documents} policies: {Chunks} sections", files.Length, chunks.Count);

        if (recreateIndex)
        {
            await DeleteIndexIfExistsAsync(cancellationToken);
        }

        // Changing the vector dimensions or a field type of an existing index fails: run with --recreate in that case
        await indexClient.CreateOrUpdateIndexAsync(
            PolicyIndex.Build(options.SearchIndexName, options.EmbeddingDimensions),
            cancellationToken: cancellationToken);
        logger.LogInformation("Index '{Index}' is ready", options.SearchIndexName);

        var documents = new List<PolicyIndexDocument>(chunks.Count);
        var tokens = 0;
        foreach (var batch in chunks.Chunk(EmbeddingBatchSize))
        {
            var embeddings = await embedder.EmbedAsync(batch.Select(c => c.EmbeddingText).ToList(), cancellationToken);
            tokens += embeddings.InputTokens;
            documents.AddRange(batch.Select((chunk, i) => PolicyIndexDocument.From(chunk, embeddings.Vectors[i])));
        }

        logger.LogInformation("Embedded {Chunks} sections using {Tokens} tokens", documents.Count, tokens);

        // Merge-or-upload by key: re-running updates the same documents instead of duplicating them
        var result = await searchClient.MergeOrUploadDocumentsAsync(documents, cancellationToken: cancellationToken);
        var failures = result.Value.Results.Where(r => !r.Succeeded).ToList();
        if (failures.Count > 0)
        {
            var details = string.Join("; ", failures.Select(f => $"{f.Key}: {f.ErrorMessage}"));
            throw new InvalidOperationException($"{failures.Count} documents failed to index: {details}");
        }

        logger.LogInformation("Uploaded {Count} documents", documents.Count);
        return new IngestionReport(files.Length, documents.Count, tokens);
    }

    private async Task DeleteIndexIfExistsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await indexClient.DeleteIndexAsync(options.SearchIndexName, cancellationToken);
            logger.LogInformation("Deleted index '{Index}'", options.SearchIndexName);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            // Nothing to delete
        }
    }
}
