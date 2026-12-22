using System.ComponentModel.DataAnnotations;

namespace FreightPolicyAgent.Infrastructure;

/// <summary>
/// Endpoints and deployment names produced by infra/deploy.ps1.
/// None of them is a secret: access is granted by RBAC, not by keys.
/// </summary>
public sealed class AzureAIOptions
{
    public const string SectionName = "AzureAI";

    /// <summary>Shared by the API and the ingestion tool, so one set of user secrets serves both.</summary>
    public const string UserSecretsId = "freight-policy-agent";

    [Required, Url]
    public string OpenAiEndpoint { get; set; } = string.Empty;

    [Required]
    public string ChatDeployment { get; set; } = string.Empty;

    [Required]
    public string EmbeddingDeployment { get; set; } = string.Empty;

    /// <summary>text-embedding-3-small returns 1536 dimensions; it must match the index vector field.</summary>
    [Range(256, 3072)]
    public int EmbeddingDimensions { get; set; } = 1536;

    [Required, Url]
    public string SearchEndpoint { get; set; } = string.Empty;

    [Required]
    public string SearchIndexName { get; set; } = "freight-policies";

    /// <summary>Fails fast at startup with every invalid setting listed.</summary>
    public static void EnsureValid(AzureAIOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true))
        {
            return;
        }

        var errors = string.Join(
            Environment.NewLine,
            results.Select(r => $"- {SectionName}:{string.Join(',', r.MemberNames)}: {r.ErrorMessage}"));

        throw new InvalidOperationException(
            $"Invalid '{SectionName}' configuration. Run infra/set-user-secrets.ps1 after deploying.{Environment.NewLine}{errors}");
    }
}
