using FreightPolicyAgent.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

// Same user secrets as the API (set by infra/set-user-secrets.ps1)
builder.Configuration.AddUserSecrets(AzureAIOptions.UserSecretsId);
builder.Services.AddFreightPolicyAgent(builder.Configuration);

using var host = builder.Build();

var options = host.Services.GetRequiredService<AzureAIOptions>();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Ingest");

logger.LogInformation(
    "Target index '{Index}' at {Endpoint}. Ingestion is implemented in step 4.",
    options.SearchIndexName,
    options.SearchEndpoint);
