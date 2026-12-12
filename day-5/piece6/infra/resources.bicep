@description('The location used for all deployed resources')
param location string = resourceGroup().location

@description('Tags that will be applied to all resources')
param tags object = {}


param quotesApiExists bool

@description('Id of the user or app to assign application roles')
param principalId string

@description('Principal type of user or app')
param principalType string

@description('Name of the existing Container Apps environment (Day 5 Task 3)')
param containerAppsEnvironmentName string

@description('Resource group of the existing Container Apps environment')
param containerAppsEnvironmentResourceGroup string

@secure()
@description('Password of the Azure SQL admin login used by the API')
param sqlAdminPassword string

@secure()
@description('Base64 HS256 signing key for the API\'s own JWTs (32+ bytes)')
param jwtSigningKey string

@secure()
@description('Password of the smoke-test user (test@example.com). Empty: no user is seeded')
param seedUserPassword string = ''

var abbrs = loadJsonContent('./abbreviations.json')
var resourceToken = uniqueString(subscription().id, resourceGroup().id, location)

// ---------- Azure SQL ----------
// The API won't start without a database (it runs EF Core migrations at
// startup), and /health reports Healthy only if the database is reachable.

var sqlAdminLogin = 'quotesadmin'

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: '${abbrs.sqlServers}${resourceToken}'
  location: location
  tags: tags
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    version: '12.0'
  }
}

// "Allow Azure services and resources to access this server" (0.0.0.0).
// Simple, but broad: any Azure-hosted client can attempt to connect (the
// password is still required). Production: private endpoint + own VNet.
resource sqlFirewallAllowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// Serverless General Purpose with the free offer: a monthly free allowance
// of vCore-seconds and 32 GB storage. When the allowance runs out the
// database pauses until next month instead of billing (AutoPause).
resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: 'QuotesDb'
  location: location
  tags: tags
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60          // minutes idle before pausing
    minCapacity: json('0.5')    // vCores when running at minimum
    maxSizeBytes: 34359738368   // 32 GB, the free offer's limit
    zoneRedundant: false
    requestedBackupStorageRedundancy: 'Local'
  }
}

// Connection Timeout=60: a paused serverless database takes up to ~1 minute
// to resume on the first connection.
var sqlConnectionString = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Initial Catalog=${sqlDatabase.name};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;'

// Monitor application with Azure Monitor
module monitoring 'br/public:avm/ptn/azd/monitoring:0.1.0' = {
  name: 'monitoring'
  params: {
    logAnalyticsName: '${abbrs.operationalInsightsWorkspaces}${resourceToken}'
    applicationInsightsName: '${abbrs.insightsComponents}${resourceToken}'
    applicationInsightsDashboardName: '${abbrs.portalDashboards}${resourceToken}'
    location: location
    tags: tags
  }
}
// Container registry
module containerRegistry 'br/public:avm/res/container-registry/registry:0.1.1' = {
  name: 'registry'
  params: {
    name: '${abbrs.containerRegistryRegistries}${resourceToken}'
    location: location
    tags: tags
    publicNetworkAccess: 'Enabled'
    roleAssignments:[
      {
        principalId: quotesApiIdentity.outputs.principalId
        principalType: 'ServicePrincipal'
        roleDefinitionIdOrName: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
      }
    ]
  }
}

// Container Apps environment: reuse the one from Task 3 instead of creating
// one. The subscription allows only 1 environment per region in Central
// India ("MaxNumberOfRegionalEnvironmentsInSubExceeded" on the first azd up).
// 'existing' = a reference only: Bicep never creates, changes or deletes it,
// and 'azd down' leaves it alone. It lives in another resource group, which
// Container Apps allows (same subscription and region).
resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' existing = {
  name: containerAppsEnvironmentName
  scope: resourceGroup(containerAppsEnvironmentResourceGroup)
}

module quotesApiIdentity 'br/public:avm/res/managed-identity/user-assigned-identity:0.2.1' = {
  name: 'quotesApiidentity'
  params: {
    name: '${abbrs.managedIdentityUserAssignedIdentities}quotesApi-${resourceToken}'
    location: location
  }
}
module quotesApiFetchLatestImage './modules/fetch-container-image.bicep' = {
  name: 'quotesApi-fetch-image'
  params: {
    exists: quotesApiExists
    name: 'quotes-api'
  }
}

module quotesApi 'br/public:avm/res/app/container-app:0.8.0' = {
  name: 'quotesApi'
  params: {
    name: 'quotes-api'
    ingressTargetPort: 8080
    // Scale to zero when idle: no compute cost, and no probes hitting the
    // database, so the serverless database can pause. Trade-off: the first
    // request after a quiet period is a cold start.
    scaleMinReplicas: 0
    scaleMaxReplicas: 3
    scaleRules: [
      {
        name: 'http-load'
        http: {
          metadata: {
            concurrentRequests: '50'   // add a replica per ~50 concurrent requests
          }
        }
      }
    ]
    // Stored encrypted in the app's configuration; read by env vars below
    // through secretRef. Never visible in 'az containerapp show'.
    secrets: {
      secureList: concat([
        {
          name: 'db-conn'
          value: sqlConnectionString
        }
        {
          name: 'jwt-key'
          value: jwtSigningKey
        }
      ], empty(seedUserPassword) ? [] : [
        {
          name: 'seed-user-password'
          value: seedUserPassword
        }
      ])
    }
    containers: [
      {
        image: quotesApiFetchLatestImage.outputs.?containers[?0].?image ?? 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
        name: 'main'
        resources: {
          cpu: json('0.5')
          memory: '1.0Gi'
        }
        env: concat([
          {
            name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
            value: monitoring.outputs.applicationInsightsConnectionString
          }
          {
            name: 'AZURE_CLIENT_ID'
            value: quotesApiIdentity.outputs.clientId
          }
          {
            name: 'PORT'
            value: '8080'
          }
          // Same names as 'docker run -e' in Task 2: "__" means ":" in .NET
          // configuration, so these become ConnectionStrings:QuotesDb and
          // Jwt:SigningKey.
          {
            name: 'ConnectionStrings__QuotesDb'
            secretRef: 'db-conn'
          }
          {
            name: 'Jwt__SigningKey'
            secretRef: 'jwt-key'
          }
        ], empty(seedUserPassword) ? [] : [
          // Day 5 Task 7: lets the smoke test log in to the deployed API.
          {
            name: 'SeedUser__Password'
            secretRef: 'seed-user-password'
          }
        ])
        // Kestrel starts listening only after the startup migrations, so the
        // startup probe allows up to ~160 s (10 s + 10 x 15 s) before liveness
        // takes over. Liveness never touches the database (Task 2 design).
        probes: [
          {
            type: 'Startup'
            httpGet: {
              path: '/health/live'
              port: 8080
            }
            initialDelaySeconds: 10
            periodSeconds: 15
            failureThreshold: 10
            timeoutSeconds: 5
          }
          {
            type: 'Liveness'
            httpGet: {
              path: '/health/live'
              port: 8080
            }
            periodSeconds: 30
            failureThreshold: 3
            timeoutSeconds: 5
          }
          {
            type: 'Readiness'
            httpGet: {
              path: '/health'
              port: 8080
            }
            periodSeconds: 30
            failureThreshold: 3
            timeoutSeconds: 10
          }
        ]
      }
    ]
    managedIdentities:{
      systemAssigned: false
      userAssignedResourceIds: [quotesApiIdentity.outputs.resourceId]
    }
    registries:[
      {
        server: containerRegistry.outputs.loginServer
        identity: quotesApiIdentity.outputs.resourceId
      }
    ]
    environmentResourceId: containerAppsEnvironment.id
    location: location
    tags: union(tags, { 'azd-service-name': 'quotes-api' })
  }
}
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = containerRegistry.outputs.loginServer
output AZURE_RESOURCE_QUOTES_API_ID string = quotesApi.outputs.resourceId
output AZURE_SQL_SERVER_NAME string = sqlServer.name
output AZURE_SQL_DATABASE_NAME string = sqlDatabase.name
