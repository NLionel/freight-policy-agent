using FreightPolicyAgent.Infrastructure;

namespace FreightPolicyAgent.Tests;

public class AzureAIOptionsTests
{
    private static AzureAIOptions ValidOptions() => new()
    {
        OpenAiEndpoint = "https://ai-fpa-test.openai.azure.com/",
        ChatDeployment = "gpt-5-mini",
        EmbeddingDeployment = "text-embedding-3-small",
        SearchEndpoint = "https://srch-fpa-test.search.windows.net",
    };

    [Fact]
    public void Valid_options_pass_validation()
    {
        var exception = Record.Exception(() => AzureAIOptions.EnsureValid(ValidOptions()));

        Assert.Null(exception);
    }

    [Fact]
    public void Missing_settings_are_all_reported()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => AzureAIOptions.EnsureValid(new AzureAIOptions()));

        Assert.Contains(nameof(AzureAIOptions.OpenAiEndpoint), exception.Message);
        Assert.Contains(nameof(AzureAIOptions.ChatDeployment), exception.Message);
        Assert.Contains(nameof(AzureAIOptions.EmbeddingDeployment), exception.Message);
        Assert.Contains(nameof(AzureAIOptions.SearchEndpoint), exception.Message);
    }

    [Fact]
    public void Endpoint_must_be_an_absolute_url()
    {
        var options = ValidOptions();
        options.SearchEndpoint = "srch-fpa-test";

        var exception = Assert.Throws<InvalidOperationException>(() => AzureAIOptions.EnsureValid(options));

        Assert.Contains(nameof(AzureAIOptions.SearchEndpoint), exception.Message);
    }
}
