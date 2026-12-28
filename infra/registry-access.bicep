// Lets identities pull images, and optionally push them.
param registryName string
param pullPrincipalIds string[]
param pushPrincipalIds string[] = []

var acrPull = '7f951dda-4ed3-4680-a7ca-43fe172d538d'
var acrPush = '8311e382-0749-4cb8-b61a-304f252e45ec'

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: registryName
}

resource pull 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for id in pullPrincipalIds: {
  scope: registry
  name: guid(registry.id, id, acrPull)
  properties: {
    principalId: id
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPull)
  }
}]

resource push 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for id in pushPrincipalIds: {
  scope: registry
  name: guid(registry.id, id, acrPush)
  properties: {
    principalId: id
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPush)
  }
}]
