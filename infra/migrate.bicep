// The one-off job that updates the database schema. It runs inside the private network, which GitHub cannot reach.
param prefix string
param environmentName string
param location string = resourceGroup().location
param registryServer string
param apiImage string

var suffix = '${prefix}-${environmentName}'

resource environment 'Microsoft.App/managedEnvironments@2025-07-01' existing = { name: 'cae-${suffix}' }
resource migrator 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-migrator-${suffix}' }
resource api 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-api-${suffix}' }
resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing = {
  name: 'psql-${suffix}-${uniqueString(resourceGroup().id)}'
}

resource job 'Microsoft.App/jobs@2025-07-01' = {
  name: 'job-migrate'
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${migrator.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 900
      replicaRetryLimit: 0
      registries: [{ server: registryServer, identity: migrator.id }]
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: apiImage
          args: ['migrate']
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'AZURE_CLIENT_ID', value: migrator.properties.clientId }
            { name: 'AZURE_TOKEN_CREDENTIALS', value: 'ManagedIdentityCredential' }
            { name: 'Database__UseEntraId', value: 'true' }
            { name: 'Database__AppRole', value: api.name }
            { name: 'Database__AppRoleObjectId', value: api.properties.principalId }
            {
              name: 'ConnectionStrings__Db'
              value: 'Host=${postgres.properties.fullyQualifiedDomainName};Database=app;Username=${migrator.name};SSL Mode=VerifyFull'
            }
          ]
        }
      ]
    }
  }
}
