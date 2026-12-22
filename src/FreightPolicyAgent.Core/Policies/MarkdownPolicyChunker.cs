using System.Text.RegularExpressions;

namespace FreightPolicyAgent.Core.Policies;

/// <summary>
/// Splits a policy document into one chunk per "##" section. The sections are short and self-contained,
/// so structure-based chunking keeps every citation meaningful; no fixed-size windows or overlap are needed.
/// </summary>
public static partial class MarkdownPolicyChunker
{
    private const string PolicyIdPrefix = "Policy ID:";

    public static IReadOnlyList<PolicyChunk> Chunk(string sourceFile, string markdown)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFile);
        ArgumentNullException.ThrowIfNull(markdown);

        string? title = null;
        string? policyId = null;
        string? section = null;
        var body = new List<string>();
        var chunks = new List<PolicyChunk>();

        foreach (var rawLine in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                title = line[2..].Trim();
            }
            else if (line.StartsWith(PolicyIdPrefix, StringComparison.Ordinal))
            {
                policyId = line[PolicyIdPrefix.Length..].Trim();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                AddSection();
                section = line[3..].Trim();
            }
            else if (section is not null)
            {
                body.Add(line);
            }
        }

        AddSection();

        if (chunks.Count == 0)
        {
            throw new InvalidDataException($"{sourceFile}: no '## ' sections found.");
        }

        return chunks;

        void AddSection()
        {
            if (section is null)
            {
                return;
            }

            if (title is null || policyId is null)
            {
                throw new InvalidDataException($"{sourceFile}: the '# Title' and '{PolicyIdPrefix}' lines must come before the first section.");
            }

            var content = string.Join('\n', body).Trim();
            body.Clear();

            if (content.Length > 0)
            {
                chunks.Add(new PolicyChunk($"{policyId}-{Slug(section)}", policyId, title, section, content, sourceFile));
            }
        }
    }

    // Search document keys accept letters, digits, '_', '-' and '='
    private static string Slug(string text) => NonAlphanumeric().Replace(text.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();
}
