using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Azure.Search.Documents.Indexes;
using FreightPolicyAgent.Core.Agent;
using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Core.Rating;
using FreightPolicyAgent.Core.Tracking;
using FreightPolicyAgent.Core.Usage;
using FreightPolicyAgent.Infrastructure.Agent;
using FreightPolicyAgent.Infrastructure.AI;
using FreightPolicyAgent.Infrastructure.Data;
using FreightPolicyAgent.Infrastructure.Ingestion;
using FreightPolicyAgent.Infrastructure.Rag;
using FreightPolicyAgent.Infrastructure.Search;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;

namespace FreightPolicyAgent.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFreightPolicyAgent(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(AzureAIOptions.SectionName).Get<AzureAIOptions>() ?? new AzureAIOptions();
        AzureAIOptions.EnsureValid(options);
        services.AddSingleton(options);

        // Prices are optional: without them the app reports tokens only
        var pricing = configuration.GetSection(PricingOptions.SectionName).Get<PricingOptions>() ?? new PricingOptions();
        services.AddSingleton(pricing);
        services.AddSingleton(new CostEstimator(pricing, options.ChatDeployment, options.EmbeddingDeployment));

        // Keyless: every client gets Entra ID tokens from the same credential
        TokenCredential credential = CreateCredential();
        services.AddSingleton(credential);

        // Semantic Kernel: Kernel + chat completion against the Azure OpenAI deployment
        services.AddKernel();
        services.AddAzureOpenAIChatCompletion(options.ChatDeployment, options.OpenAiEndpoint, credential);

        // Azure AI Search: index management (ingestion) and queries (RAG)
        services.AddSingleton(new SearchIndexClient(new Uri(options.SearchEndpoint), credential));
        services.AddSingleton(sp => sp.GetRequiredService<SearchIndexClient>().GetSearchClient(options.SearchIndexName));

        // Embeddings (Azure OpenAI SDK), hybrid retrieval and ingestion
        services.AddSingleton(new AzureOpenAIClient(new Uri(options.OpenAiEndpoint), credential));
        services.AddSingleton<ITextEmbedder, AzureOpenAITextEmbedder>();
        services.AddSingleton<IPolicyRetriever, AzureSearchPolicyRetriever>();
        services.AddSingleton<PolicyIngestionService>();
        services.AddSingleton<IPolicyQuestionAnswerer, PolicyQuestionAnswerer>();

        return services;
    }

    /// <summary>Sample TMS data and the rating engine. Files are read once at startup: invalid data fails fast.</summary>
    public static IServiceCollection AddTmsData(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var rootPath = configuration[TmsDataLoader.ConfigurationKey] ?? TmsDataLoader.DefaultRootPath;

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(TmsDataLoader.LoadRateTable(rootPath));
        services.AddSingleton<RateCalculator>();
        services.AddSingleton<IShipmentRepository>(new JsonShipmentRepository(TmsDataLoader.LoadShipments(rootPath)));

        return services;
    }

    /// <summary>Tool-calling agent. Needs AddFreightPolicyAgent and AddTmsData.</summary>
    public static IServiceCollection AddFreightAgent(this IServiceCollection services)
    {
        services.AddTransient<IFreightAgent, FreightAgent>();
        return services;
    }

    // Locally this resolves to the Azure CLI login (az login); in Azure it would resolve to a managed identity.
    // Visual Studio and VS Code are excluded: if they are signed in to another tenant (a work account, for example),
    // they come first in the chain and return a token these resources reject with 401.
    private static DefaultAzureCredential CreateCredential() => new(new DefaultAzureCredentialOptions
    {
        ExcludeVisualStudioCredential = true,
        ExcludeVisualStudioCodeCredential = true,
    });
}
