// Custom policy definitions (kept as JSON in ../policies) and one subscription assignment for each.
targetScope = 'subscription'

var definitions = [
  loadJsonContent('../policies/allowed-locations.json')
  loadJsonContent('../policies/allowed-resource-types.json')
  loadJsonContent('../policies/allowed-vm-sizes.json')
  loadJsonContent('../policies/lab-expiry-tag.json')
  loadJsonContent('../policies/deny-expensive-types.json')
  loadJsonContent('../policies/deny-paid-bastion.json')
  loadJsonContent('../policies/deny-premium-disks.json')
  loadJsonContent('../policies/deny-paid-containerapps.json')
  loadJsonContent('../policies/deny-private-link-traps.json')
  loadJsonContent('../policies/deny-paid-storage.json')
  loadJsonContent('../policies/deny-paid-functions.json')
  loadJsonContent('../policies/deny-paid-workspaces.json')
  loadJsonContent('../policies/deny-defender-sentinel.json')
  loadJsonContent('../policies/deny-paid-alerts.json')
  loadJsonContent('../policies/deny-paid-receivers.json')
]

resource definition 'Microsoft.Authorization/policyDefinitions@2023-04-01' = [for item in definitions: {
  name: item.name
  properties: {
    policyType: 'Custom'
    displayName: item.displayName
    description: item.description
    mode: item.mode
    parameters: item.parameters
    policyRule: item.policyRule
  }
}]

resource assignment 'Microsoft.Authorization/policyAssignments@2024-04-01' = [for (item, i) in definitions: {
  name: item.name
  properties: {
    displayName: item.displayName
    policyDefinitionId: definition[i].id
    enforcementMode: 'Default'
  }
}]
