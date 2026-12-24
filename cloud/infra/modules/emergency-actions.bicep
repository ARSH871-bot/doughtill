// The two budget action groups that call EmergencyStop. The function key is read here and stored only in Azure:
// never in the repository, a parameter or an output.
param functionAppName string
@secure()
param ownerEmail string

resource functionApp 'Microsoft.Web/sites@2023-12-01' existing = {
  name: functionAppName
}

var levels = [ 'labs', 'core' ]

resource actions 'Microsoft.Insights/actionGroups@2023-01-01' = [for level in levels: {
  name: 'ag-pe-stop-${level}'
  location: 'global'
  tags: {
    project: 'pizza-express'
    tier: 'guard'
  }
  properties: {
    groupShortName: 'pestop${level}'
    enabled: true
    emailReceivers: [
      { name: 'owner', emailAddress: ownerEmail, useCommonAlertSchema: true }
    ]
    webhookReceivers: [
      {
        name: 'emergency-${level}'
        serviceUri: 'https://${functionApp.properties.defaultHostName}/api/EmergencyStop?level=${level}&code=${uriComponent(listKeys('${functionApp.id}/host/default', '2023-12-01').functionKeys.default)}'
        useCommonAlertSchema: true
      }
    ]
  }
}]

output labsOffId string = actions[0].id
output coreOffId string = actions[1].id
