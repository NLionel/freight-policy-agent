using FreightPolicyAgent.Core.Policies;

namespace FreightPolicyAgent.Tests;

public class MarkdownPolicyChunkerTests
{
    private const string Sample = """
        # Hazardous Materials

        Policy ID: POL-004
        Effective: 2026-01-01

        ## Limits and restrictions

        - Up to 5,000 lb per shipment.

        ## Fee

        Hazardous shipments carry the `HAZMAT` accessorial.
        """;

    [Fact]
    public void One_chunk_per_section_with_stable_ids()
    {
        var chunks = MarkdownPolicyChunker.Chunk("POL-004.md", Sample);

        Assert.Collection(
            chunks,
            c =>
            {
                Assert.Equal("POL-004-limits-and-restrictions", c.Id);
                Assert.Equal("POL-004 / Limits and restrictions", c.Citation);
                Assert.Equal("- Up to 5,000 lb per shipment.", c.Content);
            },
            c => Assert.Equal("POL-004-fee", c.Id));
    }

    [Fact]
    public void Header_lines_stay_out_of_the_content()
    {
        var chunks = MarkdownPolicyChunker.Chunk("POL-004.md", Sample);

        Assert.All(chunks, c =>
        {
            Assert.DoesNotContain("Policy ID:", c.Content);
            Assert.DoesNotContain("Effective:", c.Content);
            Assert.Equal("Hazardous Materials", c.PolicyTitle);
        });
    }

    [Fact]
    public void Embedding_text_carries_title_and_section()
    {
        var chunk = MarkdownPolicyChunker.Chunk("POL-004.md", Sample)[1];

        Assert.StartsWith("Hazardous Materials (POL-004) > Fee", chunk.EmbeddingText);
        Assert.Contains(chunk.Content, chunk.EmbeddingText);
    }

    [Fact]
    public void Missing_policy_id_is_rejected()
    {
        var markdown = Sample.Replace("Policy ID: POL-004", string.Empty, StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() => MarkdownPolicyChunker.Chunk("POL-004.md", markdown));
    }

    [Fact]
    public void Sample_policies_produce_unique_ids()
    {
        var chunks = Directory.GetFiles(TestData.PoliciesPath, "*.md")
            .SelectMany(f => MarkdownPolicyChunker.Chunk(Path.GetFileName(f), File.ReadAllText(f)))
            .ToList();

        Assert.True(chunks.Count >= 30, $"Expected at least 30 sections, got {chunks.Count}.");
        Assert.Equal(chunks.Count, chunks.Select(c => c.Id).Distinct().Count());
        Assert.All(chunks, c => Assert.Matches("^POL-[0-9]{3}-[a-z0-9-]+$", c.Id));
    }
}
