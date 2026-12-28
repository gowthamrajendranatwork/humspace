using 'platform.bicep'

// Sizes and limits for staging. scripts/provision.sh fills in the values read from the environment.
param environmentName = 'staging'
param monthlyBudget = 50
param postgresSku = { name: 'Standard_B1ms', tier: 'Burstable' }

param prefix = readEnvironmentVariable('PREFIX')
param registryName = readEnvironmentVariable('REGISTRY')
param registryResourceGroup = readEnvironmentVariable('REGISTRY_GROUP')
param githubSubject = readEnvironmentVariable('GITHUB_SUBJECT')
param alertEmail = readEnvironmentVariable('ALERT_EMAIL')
param budgetStart = readEnvironmentVariable('BUDGET_START')
