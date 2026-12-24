// The guard itself: state table, logs, Functions on Flex Consumption, email, the GUARD-ALERT alert.
param location string
param suffix string
param functionAppName string
@secure()
param ownerEmail string

var tags = {
  project: 'pizza-express'
  tier: 'guard'
}
var storageName = 'stpeguard${suffix}'
var packageContainer = 'deploymentpackage'
var tableName = 'guardstate'

var blobDataOwnerRole = 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b'
var tableDataContributorRole = '0a9a7e1f-b9d0-4cc4-a60d-0319b160aaa3'
var emailServiceOwnerRole = '09976791-48a7-449e-bb21-39d1a415f350'

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource container 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: packageContainer
}

resource tableService 'Microsoft.Storage/storageAccounts/tableServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource stateTable 'Microsoft.Storage/storageAccounts/tableServices/tables@2023-05-01' = {
  parent: tableService
  name: tableName
}

// The daily cap keeps ingestion inside the free 5 GB a month.
resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-pe-guard'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 31
    workspaceCapping: { dailyQuotaGb: json('0.1') }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-pe-guard'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
  }
}

resource emailService 'Microsoft.Communication/emailServices@2023-04-01' = {
  name: 'email-pe-guard-${suffix}'
  location: 'global'
  tags: tags
  properties: { dataLocation: 'Australia' }
}

resource emailDomain 'Microsoft.Communication/emailServices/domains@2023-04-01' = {
  parent: emailService
  name: 'AzureManagedDomain'
  location: 'global'
  tags: tags
  properties: { domainManagement: 'AzureManaged' }
}

resource communication 'Microsoft.Communication/communicationServices@2025-05-01' = {
  name: 'acs-pe-guard-${suffix}'
  location: 'global'
  tags: tags
  properties: {
    dataLocation: 'Australia'
    linkedDomains: [ emailDomain.id ]
    // Only Entra ID (the function's managed identity) may use the service; access keys are off.
    disableLocalAuth: true
  }
}

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: 'plan-pe-guard'
  location: location
  tags: tags
  kind: 'functionapp'
  sku: {
    tier: 'FlexConsumption'
    name: 'FC1'
  }
  properties: { reserved: true }
}

// Flex Consumption takes the runtime from functionAppConfig, so FUNCTIONS_WORKER_RUNTIME is not an app setting here.
resource functionApp 'Microsoft.Web/sites@2023-12-01' = {
  name: functionAppName
  location: location
  tags: tags
  kind: 'functionapp,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storage.properties.primaryEndpoints.blob}${packageContainer}'
          authentication: { type: 'SystemAssignedIdentity' }
        }
      }
      scaleAndConcurrency: {
        instanceMemoryMB: 512
        maximumInstanceCount: 2
      }
      runtime: {
        name: 'dotnet-isolated'
        version: '10.0'
      }
    }
    siteConfig: {
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      appSettings: [
        { name: 'AzureWebJobsStorage__accountName', value: storage.name }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
        { name: 'GUARD_SUBSCRIPTION_ID', value: subscription().subscriptionId }
        { name: 'GUARD_STATE_TABLE_ENDPOINT', value: storage.properties.primaryEndpoints.table }
        { name: 'GUARD_STATE_TABLE_NAME', value: tableName }
        { name: 'GUARD_COMMUNICATION_ENDPOINT', value: 'https://${communication.properties.hostName}' }
        { name: 'GUARD_MAIL_SENDER', value: 'DoNotReply@${emailDomain.properties.fromSenderDomain}' }
        { name: 'GUARD_MAIL_RECIPIENT', value: ownerEmail }
      ]
    }
  }
  dependsOn: [ container, stateTable ]
}

resource blobRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, functionApp.id, blobDataOwnerRole)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobDataOwnerRole)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource tableRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, functionApp.id, tableDataContributorRole)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', tableDataContributorRole)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource emailRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: communication
  name: guid(communication.id, functionApp.id, emailServiceOwnerRole)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', emailServiceOwnerRole)
    principalId: functionApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource emailAlerts 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: 'ag-pe-guard-email'
  location: 'global'
  tags: tags
  properties: {
    groupShortName: 'peguard'
    enabled: true
    emailReceivers: [
      { name: 'owner', emailAddress: ownerEmail, useCommonAlertSchema: true }
    ]
  }
}

// The one log-search alert (ruling R-C11): the second way an alert reaches the owner when email sending fails.
resource guardAlert 'Microsoft.Insights/scheduledQueryRules@2021-08-01' = {
  name: 'alert-pe-guard-log'
  location: location
  tags: tags
  properties: {
    displayName: 'PE guard: GUARD-ALERT line logged'
    severity: 1
    enabled: true
    scopes: [ workspace.id ]
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    // AppTraces does not exist until the first trace arrives.
    skipQueryValidation: true
    criteria: {
      allOf: [
        {
          query: 'AppTraces\n| where TimeGenerated > ago(1h)\n| where ingestion_time() > ago(20m)\n| where Message startswith "GUARD-ALERT"'
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: false
    actions: { actionGroups: [ emailAlerts.id ] }
  }
}

output functionPrincipalId string = functionApp.identity.principalId
output stateTableEndpoint string = storage.properties.primaryEndpoints.table
