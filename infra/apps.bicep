// The two services. The release pipeline deploys this file for every merge.
// New versions start with no traffic. scripts/release.sh moves traffic once they prove healthy.
param prefix string
@allowed(['staging', 'production'])
param environmentName string
param location string = resourceGroup().location
param registryServer string
param apiImage string
param analysisImage string

@description('Name of this release, for example v1a2b3c4d. Must start with a letter.')
param version string
@description('Revisions that serve users now. Empty on the first release.')
param apiStableRevision string = ''
param analysisStableRevision string = ''

@description('Your own addresses, added by scripts/domain.sh. The release passes on what is there now, because this deployment removes any that are missing here.')
param customDomains { name: string, certificateId: string, bindingType: string }[] = []

@description('Client ID of the app registration that tokens are issued for.')
param authClientId string

@description('The Google client that hosts sign in with. Without one, only members of your own Entra directory can sign in.')
param googleClientId string = ''
@secure()
param googleClientSecret string = ''

@description('Who may open the owner page: email addresses, separated by commas.')
@secure() // Not a password, but a personal detail that deployment history should not show.
param ownerEmails string = ''

var suffix = '${prefix}-${environmentName}'
var authority = '${az.environment().authentication.loginEndpoint}${tenant().tenantId}/v2.0'

// Staging sleeps when nobody uses it. Production keeps one copy awake, so the first visitor does not wait.
// The smallest database allows 35 connections. Old and new versions run side by side during a release,
// so keep maxReplicas x databaseConnections x 2 below that.
var size = environmentName == 'production'
  ? { minReplicas: 1, maxReplicas: 3, databaseConnections: 5 }
  : { minReplicas: 0, maxReplicas: 2, databaseConnections: 8 }

resource environment 'Microsoft.App/managedEnvironments@2025-07-01' existing = { name: 'cae-${suffix}' }
resource insights 'Microsoft.Insights/components@2020-02-02' existing = { name: 'appi-${suffix}' }
resource alertGroup 'Microsoft.Insights/actionGroups@2023-01-01' existing = { name: 'ag-${suffix}' }
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-api-${suffix}' }
resource analysisIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = { name: 'id-analysis-${suffix}' }
resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing = {
  name: 'psql-${suffix}-${uniqueString(resourceGroup().id)}'
}

var probes = [
  { type: 'Startup', httpGet: { path: '/health/live', port: 8080 }, periodSeconds: 2, failureThreshold: 30 }
  { type: 'Liveness', httpGet: { path: '/health/live', port: 8080 }, periodSeconds: 10, failureThreshold: 3 }
  { type: 'Readiness', httpGet: { path: '/health/ready', port: 8080 }, periodSeconds: 5, failureThreshold: 3 }
]
var scale = {
  minReplicas: size.minReplicas
  maxReplicas: size.maxReplicas
  rules: [{ name: 'http', http: { metadata: { concurrentRequests: '50' } } }]
}
var newApiRevision = 'ca-api--${version}'
var newAnalysisRevision = 'ca-analysis--${version}'

// Azure refuses empty secrets, so leave out what is not set.
var apiSecrets = concat(
  empty(googleClientSecret) ? [] : [{ name: 'google-client-secret', value: googleClientSecret }],
  empty(ownerEmails) ? [] : [{ name: 'owner-emails', value: ownerEmails }]
)
var signInSettings = concat(
  empty(googleClientId) ? [] : [
    { name: 'Authentication__Schemes__Google__ClientId', value: googleClientId }
    { name: 'Authentication__Schemes__Google__ClientSecret', secretRef: 'google-client-secret' }
  ],
  empty(ownerEmails) ? [] : [{ name: 'Owner__Emails', secretRef: 'owner-emails' }]
)

func traffic(stable string, new string) object[] => empty(stable) || stable == new
  ? [{ revisionName: new, weight: 100 }]
  : [{ revisionName: stable, weight: 100 }, { revisionName: new, weight: 0 }]

// Private: other services in this environment can reach it, the internet cannot.
resource analysis 'Microsoft.App/containerApps@2025-07-01' = {
  name: 'ca-analysis'
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${analysisIdentity.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Multiple'
      maxInactiveRevisions: 20
      ingress: {
        external: false
        allowInsecure: false
        targetPort: 8080
        traffic: traffic(analysisStableRevision, newAnalysisRevision)
      }
      registries: [{ server: registryServer, identity: analysisIdentity.id }]
    }
    template: {
      revisionSuffix: version
      terminationGracePeriodSeconds: 30
      scale: scale
      containers: [
        {
          name: 'analysis'
          image: analysisImage
          resources: { cpu: json('0.5'), memory: '1Gi' }
          probes: probes
          env: [
            { name: 'APP_ENV', value: environmentName }
            { name: 'APP_VERSION', value: version }
            { name: 'ENTRA_TENANT_ID', value: tenant().tenantId }
            { name: 'ENTRA_AUDIENCE', value: authClientId }
            { name: 'ALLOWED_CALLER_IDS', value: string([apiIdentity.properties.principalId]) }
            { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
            { name: 'OTEL_SERVICE_NAME', value: 'analysis' }
          ]
        }
      ]
    }
  }
}

resource api 'Microsoft.App/containerApps@2025-07-01' = {
  name: 'ca-api'
  location: location
  identity: { type: 'UserAssigned', userAssignedIdentities: { '${apiIdentity.id}': {} } }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Multiple'
      maxInactiveRevisions: 20
      ingress: {
        external: true
        allowInsecure: false // Redirects HTTP to HTTPS.
        targetPort: 8080
        customDomains: customDomains
        traffic: traffic(apiStableRevision, newApiRevision)
      }
      registries: [{ server: registryServer, identity: apiIdentity.id }]
      secrets: apiSecrets
    }
    template: {
      revisionSuffix: version
      terminationGracePeriodSeconds: 30
      scale: scale
      containers: [
        {
          name: 'api'
          image: apiImage
          resources: { cpu: json('0.5'), memory: '1Gi' }
          probes: probes
          env: concat([
            { name: 'APP_VERSION', value: version }
            { name: 'AZURE_CLIENT_ID', value: apiIdentity.properties.clientId }
            { name: 'AZURE_TOKEN_CREDENTIALS', value: 'ManagedIdentityCredential' }
            { name: 'Database__UseEntraId', value: 'true' }
            {
              name: 'ConnectionStrings__Db'
              value: 'Host=${postgres.properties.fullyQualifiedDomainName};Database=app;Username=${apiIdentity.name};SSL Mode=VerifyFull;Maximum Pool Size=${size.databaseConnections}'
            }
            { name: 'Analysis__BaseUrl', value: 'https://${analysis.properties.configuration.ingress.fqdn}' }
            { name: 'Analysis__Scope', value: 'api://${authClientId}/.default' }
            { name: 'Authentication__Schemes__Bearer__Authority', value: authority }
            { name: 'Authentication__Schemes__Bearer__ValidAudiences__0', value: authClientId }
            { name: 'Authentication__Schemes__OpenIdConnect__Authority', value: authority }
            { name: 'Authentication__Schemes__OpenIdConnect__ClientId', value: authClientId }
            { name: 'Web__AssetOrigin', value: 'https://${newApiRevision}.${environment.properties.defaultDomain}' }
            { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
            { name: 'OTEL_SERVICE_NAME', value: 'api' }
          ], signInSettings)
        }
      ]
    }
  }
}

resource errorAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'alert-api-errors-${suffix}'
  location: 'global'
  properties: {
    description: 'The API returned more than 5 server errors in 5 minutes.'
    severity: 1
    enabled: true
    scopes: [api.id]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          name: 'errors'
          criterionType: 'StaticThresholdCriterion'
          metricName: 'Requests'
          dimensions: [{ name: 'statusCodeCategory', operator: 'Include', values: ['5xx'] }]
          operator: 'GreaterThan'
          threshold: 5
          timeAggregation: 'Total'
        }
      ]
    }
    actions: [{ actionGroupId: alertGroup.id }]
  }
}

resource uptimeTest 'Microsoft.Insights/webtests@2022-06-15' = {
  name: 'uptime-${suffix}'
  location: location
  kind: 'standard'
  tags: { 'hidden-link:${insights.id}': 'Resource' }
  properties: {
    SyntheticMonitorId: 'uptime-${suffix}'
    Name: 'API is up'
    Kind: 'standard'
    Enabled: true
    Frequency: 300
    Timeout: 30
    RetryEnabled: true
    Locations: [{ Id: 'us-va-ash-azr' }, { Id: 'us-il-ch1-azr' }, { Id: 'us-ca-sjc-azr' }]
    // Your own address if there is one, so a problem with its DNS or certificate also raises the alert.
    Request: { RequestUrl: 'https://${customDomains[?0].?name ?? api.properties.configuration.ingress.fqdn}/health/ready', HttpVerb: 'GET' }
    ValidationRules: { ExpectedHttpStatusCode: 200, SSLCheck: true, SSLCertRemainingLifetimeCheck: 7 }
  }
}

resource uptimeAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'alert-uptime-${suffix}'
  location: 'global'
  properties: {
    description: 'The API cannot be reached from at least two places.'
    severity: 0
    enabled: true
    scopes: [uptimeTest.id, insights.id]
    evaluationFrequency: 'PT1M'
    windowSize: 'PT15M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.WebtestLocationAvailabilityCriteria'
      webTestId: uptimeTest.id
      componentId: insights.id
      failedLocationCount: 2
    }
    actions: [{ actionGroupId: alertGroup.id }]
  }
}

output apiFqdn string = api.properties.configuration.ingress.fqdn
