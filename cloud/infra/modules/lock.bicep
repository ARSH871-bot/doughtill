// Stops the resource group (and what is in it) being deleted. Removing the lock needs Owner or User Access Administrator.
resource lock 'Microsoft.Authorization/locks@2020-05-01' = {
  name: 'pe-cannot-delete'
  properties: {
    level: 'CanNotDelete'
    notes: 'Pizza Express guard and core are never deleted by the reapers.'
  }
}
