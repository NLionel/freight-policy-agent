using FreightPolicyAgent.Infrastructure.Search;

namespace FreightPolicyAgent.Tests;

public class PolicyIndexTests
{
    [Fact]
    public void Index_has_a_key_and_a_vector_field_with_the_embedding_size()
    {
        var index = PolicyIndex.Build("freight-policies", 1536);

        var key = Assert.Single(index.Fields, f => f.IsKey == true);
        Assert.Equal(PolicyIndexDocument.IdField, key.Name);

        var vector = Assert.Single(index.Fields, f => f.VectorSearchDimensions is not null);
        Assert.Equal(PolicyIndexDocument.ContentVectorField, vector.Name);
        Assert.Equal(1536, vector.VectorSearchDimensions);
        Assert.Equal(PolicyIndex.VectorProfile, vector.VectorSearchProfileName);

        var profile = Assert.Single(index.VectorSearch!.Profiles);
        Assert.Equal(PolicyIndex.VectorAlgorithm, profile.AlgorithmConfigurationName);
    }

    [Fact]
    public void Queries_do_not_return_the_vector()
    {
        Assert.DoesNotContain(PolicyIndexDocument.ContentVectorField, PolicyIndexDocument.RetrievableFields);
    }
}
