targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the environment that can be used as part of naming resource convention')
param environmentName string

@minLength(1)
@description('Primary location for all resources')
param location string


param quotesApiExists bool

@description('Id of the user or app to assign application roles')
param principalId string

@description('Principal type of user or app')
param principalType string

// The Container Apps environment from Day 5 Task 3, reused rather than
// created (1 environment per region allowed in this subscription).
@description('Name of the existing Container Apps environment')
param containerAppsEnvironmentName string = 'thinkschool-env'

@description('Resource group of the existing Container Apps environment')
param containerAppsEnvironmentResourceGroup string = 'thinkschool-rg'

// Secrets. Values come from the azd environment (azd env set ...), stored in
// .azure/<env>/.env, which is git-ignored. @secure(): never logged or shown
// in deployment history.
@secure()
@description('Password of the Azure SQL admin login used by the API')
param sqlAdminPassword string

@secure()
@description('Base64 HS256 signing key for the API\'s own JWTs (32+ bytes)')
param jwtSigningKey string

@secure()
@description('Password of the smoke-test user (test@example.com). Empty: no user is seeded')
param seedUserPassword string = ''

// Tags that should be applied to all resources.
// 
// Note that 'azd-service-name' tags should be applied separately to service host resources.
// Example usage:
//   tags: union(tags, { 'azd-service-name': <service name in azure.yaml> })
var tags = {
  'azd-env-name': environmentName
}

// Organize resources in a resource group
resource rg 'Microsoft.Resources/resourceGroups@2021-04-01' = {
  name: 'rg-${environmentName}'
  location: location
  tags: tags
}

module resources 'resources.bicep' = {
  scope: rg
  name: 'resources'
  params: {
    location: location
    tags: tags
    principalId: principalId
    principalType: principalType
    quotesApiExists: quotesApiExists
    containerAppsEnvironmentName: containerAppsEnvironmentName
    containerAppsEnvironmentResourceGroup: containerAppsEnvironmentResourceGroup
    sqlAdminPassword: sqlAdminPassword
    jwtSigningKey: jwtSigningKey
    seedUserPassword: seedUserPassword
  }
}
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.AZURE_CONTAINER_REGISTRY_ENDPOINT
output AZURE_RESOURCE_QUOTES_API_ID string = resources.outputs.AZURE_RESOURCE_QUOTES_API_ID
output AZURE_SQL_SERVER_NAME string = resources.outputs.AZURE_SQL_SERVER_NAME
output AZURE_SQL_DATABASE_NAME string = resources.outputs.AZURE_SQL_DATABASE_NAME
