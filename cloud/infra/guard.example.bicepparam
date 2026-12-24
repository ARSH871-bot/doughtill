// Copy to guard.local.bicepparam (git-ignored) and put the real values there. Never commit them.
using 'guard.bicep'

param ownerEmail = '<your-alert-address>'
param budgetStartDate = '2027-01-01'
// Set true on the second deploy, after the Functions code has been deployed.
param deployEmergencyActions = false
