<#
.SYNOPSIS
    Checks that the signed-in user can call the models and AI Search with Entra ID tokens (no keys).
#>
$ErrorActionPreference = 'Stop'
$o = Get-Content "$PSScriptRoot/outputs.local.json" -Raw | ConvertFrom-Json

# 1) Chat model with a Microsoft Entra ID token
$aiToken = az account get-access-token --resource https://cognitiveservices.azure.com --query accessToken -o tsv
$aiHeaders = @{ Authorization = "Bearer $aiToken" }

$chatBody = @{ messages = @(@{ role = 'user'; content = 'Reply with exactly: RBAC OK' }) } | ConvertTo-Json -Depth 5
$chat = Invoke-RestMethod -Method Post -ContentType 'application/json' -Headers $aiHeaders -Body $chatBody `
    -Uri "$($o.OpenAiEndpoint)openai/deployments/$($o.ChatDeployment)/chat/completions?api-version=2025-04-01-preview"
Write-Host "Chat      : $($chat.choices[0].message.content) (total tokens: $($chat.usage.total_tokens))"

# 2) Embeddings
$embBody = @{ input = 'LTL freight class 70, liftgate accessorial' } | ConvertTo-Json
$emb = Invoke-RestMethod -Method Post -ContentType 'application/json' -Headers $aiHeaders -Body $embBody `
    -Uri "$($o.OpenAiEndpoint)openai/deployments/$($o.EmbeddingDeployment)/embeddings?api-version=2024-10-21"
Write-Host "Embedding : $($emb.data[0].embedding.Count) dimensions"

# 3) AI Search data plane with a token for search.azure.com
$searchToken = az account get-access-token --resource https://search.azure.com --query accessToken -o tsv
$indexes = Invoke-RestMethod -Headers @{ Authorization = "Bearer $searchToken" } `
    -Uri "$($o.SearchEndpoint)/indexes?api-version=2024-07-01"
Write-Host "AI Search : $($indexes.value.Count) indexes (0 expected for now)"
