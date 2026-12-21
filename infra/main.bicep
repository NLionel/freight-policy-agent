// freight-policy-agent infrastructure (resource group scope)
// - Azure AI Services (Foundry resource) with keys disabled: Entra ID / RBAC only
// - Model deployments: chat (gpt-5-mini) + embeddings (text-embedding-3-small), Global Standard
// - Azure AI Search, Free tier
// - Data-plane role assignments for the developer (or a managed identity later)

@description('Object ID of the user or service principal that receives the data-plane roles.')
param principalId string

@allowed([
  'User'
  'ServicePrincipal'
])
param principalType string = 'User'

param location string = resourceGroup().location

@description('AI Search location. Change it only if the Free tier is not available in the main region.')
param searchLocation string = location

param chatModel string = 'gpt-5-mini'
param chatModelVersion string = '2025-08-07'
param embeddingModel string = 'text-embedding-3-small'
param embeddingModelVersion string = '1'

@description('Capacity in thousands of tokens per minute. It is a rate limit, not a fixed cost.')
param capacity int = 50

var suffix = uniqueString(resourceGroup().id)
var aiName = 'ai-fpa-${suffix}'
var searchName = 'srch-fpa-${suffix}'
var tags = {
  project: 'freight-policy-agent'
}

// Built-in role definition IDs (same in every tenant)
var roles = {
  cognitiveServicesOpenAiUser: '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
  searchIndexDataContributor: '8ebe5a00-799e-43f5-93ac-243d3dce84a7'
  searchServiceContributor: '7ca78c08-252a-4471-8644-bb5ff32d4ba0'
}

resource ai 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: aiName
  location: location
  tags: tags
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: aiName // required for Entra ID authentication
    disableLocalAuth: true // no API keys: every call needs a token and a role
    publicNetworkAccess: 'Enabled'
  }
}

resource chat 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: ai
  name: chatModel
  sku: {
    name: 'GlobalStandard'
    capacity: capacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: chatModel
      version: chatModelVersion
    }
  }
}

// Deployments on the same account must be created one at a time
resource embedding 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: ai
  name: embeddingModel
  sku: {
    name: 'GlobalStandard'
    capacity: capacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: embeddingModel
      version: embeddingModelVersion
    }
  }
  dependsOn: [
    chat
  ]
}

resource search 'Microsoft.Search/searchServices@2023-11-01' = {
  name: searchName
  location: searchLocation
  tags: tags
  sku: {
    name: 'free'
  }
  properties: {
    // Accept Entra ID tokens on the data plane (keys stay available but the app does not use them)
    authOptions: {
      aadOrApiKey: {
        aadAuthFailureMode: 'http401WithBearerChallenge'
      }
    }
  }
}

// Call chat and embeddings deployments
resource openAiUserRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: ai
  name: guid(ai.id, principalId, roles.cognitiveServicesOpenAiUser)
  properties: {
    principalId: principalId
    principalType: principalType
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.cognitiveServicesOpenAiUser)
  }
}

// Read/write documents (Index Data Contributor) and create/update indexes (Service Contributor)
var searchRoleIds = [
  roles.searchIndexDataContributor
  roles.searchServiceContributor
]

resource searchRoles 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for roleId in searchRoleIds: {
    scope: search
    name: guid(search.id, principalId, roleId)
    properties: {
      principalId: principalId
      principalType: principalType
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleId)
    }
  }
]

output aiAccountName string = ai.name
output openAiEndpoint string = 'https://${aiName}.openai.azure.com/'
output chatDeployment string = chat.name
output embeddingDeployment string = embedding.name
output searchEndpoint string = 'https://${searchName}.search.windows.net'
