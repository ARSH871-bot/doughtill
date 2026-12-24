// Pizza Express Cloud safety net (Phase 0): everything that stops a forgotten resource or a month over NZ$10.
// Deploy at subscription scope, in australiaeast, into a subscription used only for this project.
targetScope = 'subscription'

@description('Region for everything that is not global.')
@allowed([ 'australiaeast' ])
param location string = 'australiaeast'

@description('Where budget, anomaly and guard alerts go. Set it in a git-ignored *.local.bicepparam only.')
@secure()
param ownerEmail string

@description('First day of the month the budgets start, yyyy-MM-01. Keep the same value on later deploys.')
param budgetStartDate string

@description('Monthly budget in the billing currency (NZD).')
param budgetAmount int = 10

@description('False on the first deploy (no function code yet, so no function key). True once the Functions code is deployed: adds the 60% and 80% emergency webhooks.')
param deployEmergencyActions bool = false

@description('Start of the cost anomaly alert; it lasts one year from here and each deploy renews it.')
param anomalyStartDate string = dateTimeAdd(utcNow(), 'P1D')

var guardGroupName = 'rg-pe-guard'
var coreGroupName = 'rg-pe-core'
var suffix = uniqueString(subscription().id)
var functionAppName = 'func-pe-guard-${suffix}'

// Built-in role definition ids (the same in every Azure tenant).
var contributorRole = 'b24988ac-6180-42a0-ab88-20f7382dd24c'
var costManagementReaderRole = '72fafb9e-0641-4937-9268-a91bfd8191a3'

resource guardGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: guardGroupName
  location: location
  tags: {
    project: 'pizza-express'
    tier: 'guard'
  }
}

resource coreGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: coreGroupName
  location: location
  tags: {
    project: 'pizza-express'
    tier: 'core'
  }
}

module policies 'modules/policy.bicep' = {
  name: 'pe-policies'
}

module guard 'modules/guard-resources.bicep' = {
  name: 'pe-guard-resources'
  scope: guardGroup
  params: {
    location: location
    suffix: suffix
    functionAppName: functionAppName
    ownerEmail: ownerEmail
  }
}

// The reaper identity: Contributor (delete lab groups) and cost data. Never Owner or User Access Administrator,
// so it cannot remove the CanNotDelete locks below.
resource reaperContributor 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(subscription().id, functionAppName, contributorRole)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributorRole)
    principalId: guard.outputs.functionPrincipalId
    principalType: 'ServicePrincipal'
  }
}

resource reaperCostReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(subscription().id, functionAppName, costManagementReaderRole)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', costManagementReaderRole)
    principalId: guard.outputs.functionPrincipalId
    principalType: 'ServicePrincipal'
  }
}

module guardLock 'modules/lock.bicep' = {
  name: 'pe-lock-guard'
  scope: guardGroup
  dependsOn: [ guard ]
}

module coreLock 'modules/lock.bicep' = {
  name: 'pe-lock-core'
  scope: coreGroup
}

module emergency 'modules/emergency-actions.bicep' = if (deployEmergencyActions) {
  name: 'pe-emergency-actions'
  scope: guardGroup
  dependsOn: [ guard ]
  params: {
    functionAppName: functionAppName
    ownerEmail: ownerEmail
  }
}

module budget 'modules/budget.bicep' = {
  name: 'pe-budget'
  params: {
    ownerEmail: ownerEmail
    startDate: budgetStartDate
    amount: budgetAmount
    anomalyStartDate: anomalyStartDate
    labsOffActionGroupId: deployEmergencyActions ? emergency!.outputs.labsOffId : ''
    coreOffActionGroupId: deployEmergencyActions ? emergency!.outputs.coreOffId : ''
  }
}

output functionAppName string = functionAppName
output guardResourceGroup string = guardGroupName
output stateTableEndpoint string = guard.outputs.stateTableEndpoint
