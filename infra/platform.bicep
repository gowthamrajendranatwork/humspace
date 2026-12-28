// Everything that rarely changes for one environment: network, database, identities, monitoring.
// A person runs this with scripts/provision.sh. The release pipeline cannot change it.

@description('Short name used in every resource name.')
@minLength(3)
@maxLength(10)
param prefix string
@allowed(['staging', 'production'])
param environmentName string
param location string = resourceGroup().location

@description('Shared registry, and the resource group it is in.')
param registryName string
param registryResourceGroup string

@description('Subject of the GitHub token allowed to deploy here, for example repo:me@1/app@2:environment:staging')
param githubSubject string

@description('Receives alerts and budget warnings.')
param alertEmail string
@description('Monthly budget for this environment, in your billing currency.')
param monthlyBudget int
@description('First day of the month the budget starts, for example 2027-01-01. It cannot be changed later.')
param budgetStart string

@description('Database size, for example Standard_B1ms in the Burstable tier.')
param postgresSku { name: string, tier: 'Burstable' | 'GeneralPurpose' | 'MemoryOptimized' }
param postgresStorageGb int = 32
@minValue(7)
@maxValue(35)
param backupRetentionDays int = 7
@description('Adds a standby database in another zone. Needs GeneralPurpose or MemoryOptimized, and roughly doubles the database cost.')
param highAvailability bool = false
@description('Spreads containers across zones. It cannot be changed after creation.')
param zoneRedundant bool = false

var suffix = '${prefix}-${environmentName}'
var isProduction = environmentName == 'production'

// ---------- Network ----------

resource databaseNsg 'Microsoft.Network/networkSecurityGroups@2024-05-01' = {
  name: 'nsg-db-${suffix}'
  location: location
  properties: {
    securityRules: [
      {
        name: 'allow-postgres-from-apps'
        properties: {
          priority: 100
          direction: 'Inbound'
          access: 'Allow'
          protocol: 'Tcp'
          sourceAddressPrefix: '10.20.0.0/23'
          sourcePortRange: '*'
          destinationAddressPrefix: '10.20.2.0/28'
          destinationPortRange: '5432'
        }
      }
      {
        name: 'allow-postgres-within-subnet' // Needed by the standby server.
        properties: {
          priority: 110
          direction: 'Inbound'
          access: 'Allow'
          protocol: 'Tcp'
          sourceAddressPrefix: '10.20.2.0/28'
          sourcePortRange: '*'
          destinationAddressPrefix: '10.20.2.0/28'
          destinationPortRange: '5432'
        }
      }
      {
        name: 'deny-everything-else'
        properties: {
          priority: 4000
          direction: 'Inbound'
          access: 'Deny'
          protocol: '*'
          sourceAddressPrefix: 'VirtualNetwork'
          sourcePortRange: '*'
          destinationAddressPrefix: '*'
          destinationPortRange: '*'
        }
      }
    ]
  }
}

resource network 'Microsoft.Network/virtualNetworks@2024-05-01' = {
  name: 'vnet-${suffix}'
  location: location
  properties: {
    addressSpace: { addressPrefixes: ['10.20.0.0/16'] }
    subnets: [
      {
        name: 'apps'
        properties: {
          addressPrefix: '10.20.0.0/23'
          delegations: [{ name: 'apps', properties: { serviceName: 'Microsoft.App/environments' } }]
        }
      }
      {
        name: 'database'
        properties: {
          addressPrefix: '10.20.2.0/28'
          networkSecurityGroup: { id: databaseNsg.id }
          delegations: [{ name: 'database', properties: { serviceName: 'Microsoft.DBforPostgreSQL/flexibleServers' } }]
          serviceEndpoints: [{ service: 'Microsoft.Storage' }]
        }
      }
    ]
  }

  resource apps 'subnets' existing = { name: 'apps' }
  resource database 'subnets' existing = { name: 'database' }
}

resource databaseDns 'Microsoft.Network/privateDnsZones@2020-06-01' = {
  name: '${suffix}.private.postgres.database.azure.com'
  location: 'global'

  resource link 'virtualNetworkLinks' = {
    name: 'vnet'
    location: 'global'
    properties: { registrationEnabled: false, virtualNetwork: { id: network.id } }
  }
}

// ---------- Identities: one per job, each with only what it needs ----------

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-api-${suffix}'
  location: location
}

resource analysisIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-analysis-${suffix}'
  location: location
}

resource migratorIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-migrator-${suffix}'
  location: location
}

resource deployIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-deploy-${suffix}'
  location: location

  // GitHub proves who it is with a short-lived token, so there is no Azure key to store or leak.
  resource github 'federatedIdentityCredentials' = {
    name: 'github'
    properties: {
      issuer: 'https://token.actions.githubusercontent.com'
      subject: githubSubject
      audiences: ['api://AzureADTokenExchange']
    }
  }
}

// Contributor on this resource group only. It cannot grant access to anyone or remove the database lock.
resource deployRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, deployIdentity.id, 'contributor')
  properties: {
    principalId: deployIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'b24988ac-6180-42a0-ab88-20f7382dd24c')
  }
}

module registryAccess 'registry-access.bicep' = {
  name: 'registry-access-${environmentName}'
  scope: resourceGroup(registryResourceGroup)
  params: {
    registryName: registryName
    pullPrincipalIds: [
      apiIdentity.properties.principalId
      analysisIdentity.properties.principalId
      migratorIdentity.properties.principalId
    ]
    // Images are built once, by the staging deployment. Production can only run what staging pushed.
    pushPrincipalIds: isProduction ? [] : [deployIdentity.properties.principalId]
  }
}

// ---------- Database ----------

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: 'psql-${suffix}-${uniqueString(resourceGroup().id)}'
  location: location
  sku: postgresSku
  properties: {
    version: '18'
    storage: { storageSizeGB: postgresStorageGb, autoGrow: 'Enabled' }
    backup: { backupRetentionDays: backupRetentionDays, geoRedundantBackup: 'Disabled' }
    highAvailability: { mode: highAvailability ? 'ZoneRedundant' : 'Disabled' }
    authConfig: { activeDirectoryAuth: 'Enabled', passwordAuth: 'Disabled', tenantId: tenant().tenantId }
    network: {
      delegatedSubnetResourceId: network::database.id
      privateDnsZoneArmResourceId: databaseDns.id
      publicNetworkAccess: 'Disabled'
    }
  }
  dependsOn: [databaseDns::link]

  resource app 'databases' = {
    name: 'app'
  }

  resource slowQueries 'configurations' = {
    name: 'log_min_duration_statement'
    properties: { value: '1000', source: 'user-override' }
    dependsOn: [app]
  }
}

module databaseAdmin 'database-admin.bicep' = {
  name: 'database-admin-${environmentName}'
  params: {
    serverName: postgres.name
    principalId: migratorIdentity.properties.principalId
    principalName: migratorIdentity.name
  }
  dependsOn: [postgres::slowQueries]
}

resource databaseLock 'Microsoft.Authorization/locks@2020-05-01' = if (isProduction) {
  scope: postgres
  name: 'do-not-delete'
  properties: { level: 'CanNotDelete', notes: 'Holds production data.' }
}

// ---------- Monitoring ----------

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${suffix}'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: isProduction ? 90 : 30
    workspaceCapping: { dailyQuotaGb: isProduction ? 5 : 1 }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-${suffix}'
  location: location
  kind: 'web'
  properties: { Application_Type: 'web', WorkspaceResourceId: logs.id }
}

resource databaseLogs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  scope: postgres
  name: 'logs'
  properties: { workspaceId: logs.id, logs: [{ categoryGroup: 'allLogs', enabled: true }] }
}

resource alertGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: 'ag-${suffix}'
  location: 'global'
  properties: {
    enabled: true
    groupShortName: isProduction ? 'prod' : 'staging'
    emailReceivers: [{ name: 'owner', emailAddress: alertEmail, useCommonAlertSchema: true }]
  }
}

resource databaseAlerts 'Microsoft.Insights/metricAlerts@2018-03-01' = [for alert in [
  { name: 'storage', metric: 'storage_percent' }
  { name: 'cpu', metric: 'cpu_percent' }
]: {
  name: 'alert-db-${alert.name}-${suffix}'
  location: 'global'
  properties: {
    description: 'Database ${alert.name} has been above 80% for 15 minutes.'
    severity: 2
    enabled: true
    scopes: [postgres.id]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: alert.name
          criterionType: 'StaticThresholdCriterion'
          metricName: alert.metric
          operator: 'GreaterThan'
          threshold: 80
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [{ actionGroupId: alertGroup.id }]
  }
}]

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = {
  name: 'budget-${suffix}'
  properties: {
    category: 'Cost'
    amount: monthlyBudget
    timeGrain: 'Monthly'
    timePeriod: { startDate: budgetStart }
    notifications: {
      half: { enabled: true, operator: 'GreaterThan', threshold: 50, contactEmails: [alertEmail] }
      most: { enabled: true, operator: 'GreaterThan', threshold: 80, contactEmails: [alertEmail] }
      all: { enabled: true, operator: 'GreaterThan', threshold: 100, contactEmails: [alertEmail] }
    }
  }
}

// ---------- Container Apps environment ----------

resource apps 'Microsoft.App/managedEnvironments@2025-07-01' = {
  name: 'cae-${suffix}'
  location: location
  properties: {
    zoneRedundant: zoneRedundant
    vnetConfiguration: { infrastructureSubnetId: network::apps.id, internal: false }
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
    peerTrafficConfiguration: { encryption: { enabled: true } } // Encrypts traffic between services. Off by default in Azure.
    appLogsConfiguration: { destination: 'azure-monitor' }
  }
}

resource appLogs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  scope: apps
  name: 'logs'
  properties: { workspaceId: logs.id, logs: [{ categoryGroup: 'allLogs', enabled: true }] }
}

output deployClientId string = deployIdentity.properties.clientId
output postgresHost string = postgres.properties.fullyQualifiedDomainName
