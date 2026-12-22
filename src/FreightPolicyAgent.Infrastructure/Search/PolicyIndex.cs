using System.Text.Json.Serialization;
using Azure.Search.Documents.Indexes.Models;
using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Infrastructure.Search;

/// <summary>Schema of the policy index: keyword fields for BM25 plus one vector field, for hybrid search.</summary>
public static class PolicyIndex
{
    public const string VectorProfile = "policy-vector-profile";
    public const string VectorAlgorithm = "policy-hnsw";

    public static SearchIndex Build(string name, int dimensions) => new(name)
    {
        Fields =
        {
            new SimpleField(PolicyIndexDocument.IdField, SearchFieldDataType.String) { IsKey = true },
            new SimpleField(PolicyIndexDocument.PolicyIdField, SearchFieldDataType.String) { IsFilterable = true, IsFacetable = true },
            new SearchableField(PolicyIndexDocument.PolicyTitleField) { AnalyzerName = LexicalAnalyzerName.EnMicrosoft },
            new SearchableField(PolicyIndexDocument.SectionField) { AnalyzerName = LexicalAnalyzerName.EnMicrosoft },
            new SearchableField(PolicyIndexDocument.ContentField) { AnalyzerName = LexicalAnalyzerName.EnMicrosoft },
            new SimpleField(PolicyIndexDocument.SourceFileField, SearchFieldDataType.String),
            new VectorSearchField(PolicyIndexDocument.ContentVectorField, dimensions, VectorProfile),
        },
        VectorSearch = new VectorSearch
        {
            Profiles = { new VectorSearchProfile(VectorProfile, VectorAlgorithm) },
            Algorithms = { new HnswAlgorithmConfiguration(VectorAlgorithm) },
        },
    };
}

public sealed class PolicyIndexDocument
{
    public const string IdField = "id";
    public const string PolicyIdField = "policyId";
    public const string PolicyTitleField = "policyTitle";
    public const string SectionField = "section";
    public const string ContentField = "content";
    public const string SourceFileField = "sourceFile";
    public const string ContentVectorField = "contentVector";

    /// <summary>Fields returned by queries. The vector is left out: it is large and the app does not need it back.</summary>
    public static readonly string[] RetrievableFields =
        [IdField, PolicyIdField, PolicyTitleField, SectionField, ContentField, SourceFileField];

    [JsonPropertyName(IdField)]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName(PolicyIdField)]
    public string PolicyId { get; set; } = string.Empty;

    [JsonPropertyName(PolicyTitleField)]
    public string PolicyTitle { get; set; } = string.Empty;

    [JsonPropertyName(SectionField)]
    public string Section { get; set; } = string.Empty;

    [JsonPropertyName(ContentField)]
    public string Content { get; set; } = string.Empty;

    [JsonPropertyName(SourceFileField)]
    public string SourceFile { get; set; } = string.Empty;

    [JsonPropertyName(ContentVectorField)]
    public float[]? ContentVector { get; set; }

    public static PolicyIndexDocument From(PolicyChunk chunk, float[] vector)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        return new PolicyIndexDocument
        {
            Id = chunk.Id,
            PolicyId = chunk.PolicyId,
            PolicyTitle = chunk.PolicyTitle,
            Section = chunk.Section,
            Content = chunk.Content,
            SourceFile = chunk.SourceFile,
            ContentVector = vector,
        };
    }

    public PolicyChunk ToChunk() => new(Id, PolicyId, PolicyTitle, Section, Content, SourceFile);
}
