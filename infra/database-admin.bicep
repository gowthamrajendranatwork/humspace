// Makes the migration identity the database administrator. It is the only one, and it has no password.
param serverName string
param principalId string
param principalName string

resource server 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing = {
  name: serverName

  resource admin 'administrators' = {
    name: principalId
    properties: { principalName: principalName, principalType: 'ServicePrincipal', tenantId: tenant().tenantId }
  }
}
