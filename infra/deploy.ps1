<#
.SYNOPSIS
    Creates or updates the freight-policy-agent infrastructure. Safe to run more than once.
.EXAMPLE
    .\infra\deploy.ps1
.EXAMPLE
    .\infra\deploy.ps1 -SearchLocation centralus
#>
param(
    [string]$ResourceGroup = 'rg-freight-policy-agent',
    [string]$Location = 'eastus2',
    # AI Search Free capacity varies by region; override it when the main region is full
    [string]$SearchLocation = $Location
)
$ErrorActionPreference = 'Stop'

# az is a native executable: PowerShell does not stop on its errors, so check the exit code
function Invoke-Az {
    $output = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args -join ' ') failed (exit code $LASTEXITCODE)" }
    $output
}

$principalId = Invoke-Az ad signed-in-user show --query id -o tsv
Write-Host "Signed-in user object ID: $principalId"

Write-Host "Creating resource group $ResourceGroup in $Location..."
Invoke-Az group create --name $ResourceGroup --location $Location --tags project=freight-policy-agent | Out-Null

Write-Host 'Deploying main.bicep (3-6 minutes)...'
$json = Invoke-Az deployment group create `
    --resource-group $ResourceGroup `
    --name "fpa-$(Get-Date -Format yyyyMMdd-HHmmss)" `
    --template-file "$PSScriptRoot/main.bicep" `
    --parameters principalId=$principalId searchLocation=$SearchLocation `
    --query properties.outputs -o json
$outputs = ($json -join "`n") | ConvertFrom-Json

$result = [pscustomobject]@{
    ResourceGroup       = $ResourceGroup
    AiAccountName       = $outputs.aiAccountName.value
    OpenAiEndpoint      = $outputs.openAiEndpoint.value
    ChatDeployment      = $outputs.chatDeployment.value
    EmbeddingDeployment = $outputs.embeddingDeployment.value
    SearchEndpoint      = $outputs.searchEndpoint.value
}

# Endpoints are not secrets, but this file is local to each environment (git-ignored)
$result | ConvertTo-Json | Set-Content -Path "$PSScriptRoot/outputs.local.json" -Encoding utf8
$result | Format-List
Write-Host 'Saved to infra/outputs.local.json. Role assignments can take up to 10 minutes to apply.'
