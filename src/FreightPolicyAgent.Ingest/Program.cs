using FreightPolicyAgent.Core.Policies;
using FreightPolicyAgent.Infrastructure;
using FreightPolicyAgent.Infrastructure.Data;
using FreightPolicyAgent.Infrastructure.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Usage:
//   dotnet run --project src/FreightPolicyAgent.Ingest                       -> index the policies
//   dotnet run --project src/FreightPolicyAgent.Ingest -- --recreate         -> delete the index first
//   dotnet run --project src/FreightPolicyAgent.Ingest -- search "<question>" -> hybrid search, top 3

var builder = Host.CreateApplicationBuilder(args);

// Same user secrets as the API (set by infra/set-user-secrets.ps1)
builder.Configuration.AddUserSecrets(AzureAIOptions.UserSecretsId);
builder.Services.AddFreightPolicyAgent(builder.Configuration);

using var host = builder.Build();

var dataRoot = builder.Configuration[TmsDataLoader.ConfigurationKey] ?? TmsDataLoader.DefaultRootPath;

if (args.Length > 0 && args[0].Equals("search", StringComparison.OrdinalIgnoreCase))
{
    var query = string.Join(' ', args.Skip(1));
    if (string.IsNullOrWhiteSpace(query))
    {
        Console.Error.WriteLine("Usage: search \"<question>\"");
        return 1;
    }

    var retriever = host.Services.GetRequiredService<IPolicyRetriever>();
    var passages = (await retriever.SearchAsync(query, top: 3)).Passages;

    Console.WriteLine($"Query: {query}");
    foreach (var (passage, rank) in passages.Select((p, i) => (p, i + 1)))
    {
        var preview = passage.Chunk.Content.ReplaceLineEndings(" ");
        Console.WriteLine();
        Console.WriteLine($"{rank}. [{passage.Chunk.Citation}] score {passage.Score:0.0000}");
        Console.WriteLine($"   {(preview.Length > 160 ? preview[..160] + "..." : preview)}");
    }

    return 0;
}

var ingestion = host.Services.GetRequiredService<PolicyIngestionService>();
var report = await ingestion.RunAsync(
    Path.Combine(dataRoot, "policies"),
    recreateIndex: args.Contains("--recreate", StringComparer.OrdinalIgnoreCase));

Console.WriteLine($"Done: {report.Documents} policies, {report.Chunks} sections, {report.EmbeddingTokens} embedding tokens.");
return 0;
