// One small database, only to see if a region has room for it. Used and deleted by scripts/find-region.sh.
param location string
@description('Different on each run, because Azure can keep a deleted name reserved for a while.')
param run string

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: 'psql-try-${uniqueString(resourceGroup().id, location, run)}'
  location: location
  sku: { name: 'Standard_B1ms', tier: 'Burstable' }
  properties: {
    version: '18'
    storage: { storageSizeGB: 32 }
    authConfig: { activeDirectoryAuth: 'Enabled', passwordAuth: 'Disabled', tenantId: tenant().tenantId }
    network: { publicNetworkAccess: 'Disabled' }
  }
}
