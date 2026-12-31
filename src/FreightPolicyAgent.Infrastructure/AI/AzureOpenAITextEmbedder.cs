using Azure.AI.OpenAI;
using FreightPolicyAgent.Infrastructure.Telemetry;
using OpenAI.Embeddings;

namespace FreightPolicyAgent.Infrastructure.AI;

public sealed record EmbeddingBatch(IReadOnlyList<float[]> Vectors, int InputTokens);

public interface ITextEmbedder
{
    Task<EmbeddingBatch> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken = default);
}

/// <summary>Embeddings through the Azure OpenAI SDK, with the same Entra ID credential as the rest of the app.</summary>
public sealed class AzureOpenAITextEmbedder : ITextEmbedder
{
    private readonly EmbeddingClient _client;
    private readonly string _deployment;
    private readonly int _dimensions;

    public AzureOpenAITextEmbedder(AzureOpenAIClient client, AzureAIOptions options)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);

        _client = client.GetEmbeddingClient(options.EmbeddingDeployment);
        _deployment = options.EmbeddingDeployment;
        _dimensions = options.EmbeddingDimensions;
    }

    public async Task<EmbeddingBatch> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        using var activity = FreightTelemetry.StartEmbeddings(_deployment);
        try
        {
            OpenAIEmbeddingCollection embeddings = await _client.GenerateEmbeddingsAsync(
                inputs,
                new EmbeddingGenerationOptions { Dimensions = _dimensions },
                cancellationToken);

            activity?.SetTag("gen_ai.usage.input_tokens", embeddings.Usage.InputTokenCount);
            return new EmbeddingBatch(
                embeddings.OrderBy(e => e.Index).Select(e => e.ToFloats().ToArray()).ToList(),
                embeddings.Usage.InputTokenCount);
        }
        catch (Exception ex)
        {
            activity.SetError(ex);
            throw;
        }
    }
}
