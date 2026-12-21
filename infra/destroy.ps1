<#
.SYNOPSIS
    Deletes everything, including the soft-deleted AI Services account, so deploy.ps1 can recreate it with the same name.
#>
param(
    [string]$ResourceGroup = 'rg-freight-policy-agent',
    [string]$Location = 'eastus2'
)

if ((az group exists --name $ResourceGroup) -ne 'true') {
    Write-Host "Resource group $ResourceGroup does not exist. Nothing to delete."
    return
}

# AI Services accounts are soft-deleted for 48 days and keep their subdomain reserved.
# Purging frees the name; a soft-deleted account has no cost.
$accounts = az cognitiveservices account list --resource-group $ResourceGroup --query '[].name' -o tsv
foreach ($name in $accounts) {
    Write-Host "Deleting and purging AI Services account $name..."
    az cognitiveservices account delete --resource-group $ResourceGroup --name $name
    az cognitiveservices account purge --resource-group $ResourceGroup --name $name --location $Location
}

Write-Host "Deleting resource group $ResourceGroup (runs in the background)..."
az group delete --name $ResourceGroup --yes --no-wait
Write-Host "Check in a few minutes with: az group exists --name $ResourceGroup"
