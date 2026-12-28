using 'platform.bicep'

// Sizes and limits for production. scripts/provision.sh fills in the values read from the environment.
param environmentName = 'production'
param monthlyBudget = 50
// Smallest size, enough for a first launch. Next step up: { name: 'Standard_D2ds_v5', tier: 'GeneralPurpose' }.
// When you change it, raise databaseConnections in apps.bicep too.
param postgresSku = { name: 'Standard_B1ms', tier: 'Burstable' }
param backupRetentionDays = 35
param zoneRedundant = true // Cannot be changed after creation.

param prefix = readEnvironmentVariable('PREFIX')
param registryName = readEnvironmentVariable('REGISTRY')
param registryResourceGroup = readEnvironmentVariable('REGISTRY_GROUP')
param githubSubject = readEnvironmentVariable('GITHUB_SUBJECT')
param alertEmail = readEnvironmentVariable('ALERT_EMAIL')
param budgetStart = readEnvironmentVariable('BUDGET_START')
