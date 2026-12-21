<#
.SYNOPSIS
    Copies the deployment outputs (infra/outputs.local.json) into the .NET user secrets
    shared by the API and the ingestion tool. Run it after deploy.ps1.
#>
$ErrorActionPreference = 'Stop'
$secretsId = 'freight-policy-agent'   # must match AzureAIOptions.UserSecretsId

$o = Get-Content "$PSScriptRoot/outputs.local.json" -Raw | ConvertFrom-Json

$values = [ordered]@{
    'AzureAI:OpenAiEndpoint'      = $o.OpenAiEndpoint
    'AzureAI:ChatDeployment'      = $o.ChatDeployment
    'AzureAI:EmbeddingDeployment' = $o.EmbeddingDeployment
    'AzureAI:SearchEndpoint'      = $o.SearchEndpoint
}

foreach ($key in $values.Keys) {
    dotnet user-secrets set $key $values[$key] --id $secretsId | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "dotnet user-secrets set $key failed (exit code $LASTEXITCODE)" }
}

dotnet user-secrets list --id $secretsId
