// One container registry, shared by staging and production, so the exact image that was tested is the one released.
@description('Short name used in every resource name.')
@minLength(3)
@maxLength(10)
param prefix string
param location string = resourceGroup().location

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: '${prefix}${uniqueString(resourceGroup().id)}'
  location: location
  sku: { name: 'Basic' }
  properties: {
    adminUserEnabled: false // No registry password exists. Access is by identity only.
  }
}

output name string = registry.name
