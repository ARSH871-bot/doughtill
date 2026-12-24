// NZ$10 a month. A budget holds at most five notifications, so the emergency thresholds are a second budget.
targetScope = 'subscription'

@secure()
param ownerEmail string
param startDate string
param amount int
param anomalyStartDate string
@description('Empty until the emergency action groups exist.')
param labsOffActionGroupId string
param coreOffActionGroupId string

var actualThresholds = [ 25, 50, 75, 90 ]
var actualAlerts = toObject(actualThresholds, percent => 'actual${percent}', percent => {
  enabled: true
  operator: 'GreaterThanOrEqualTo'
  threshold: percent
  thresholdType: 'Actual'
  contactEmails: [ ownerEmail ]
})

resource monthly 'Microsoft.Consumption/budgets@2023-05-01' = {
  name: 'budget-pe-monthly'
  properties: {
    category: 'Cost'
    amount: amount
    timeGrain: 'Monthly'
    timePeriod: { startDate: startDate }
    notifications: union(actualAlerts, {
      forecast100: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [ ownerEmail ]
      }
    })
  }
}

resource emergencyBudget 'Microsoft.Consumption/budgets@2023-05-01' = if (!empty(labsOffActionGroupId) && !empty(coreOffActionGroupId)) {
  name: 'budget-pe-emergency'
  properties: {
    category: 'Cost'
    amount: amount
    timeGrain: 'Monthly'
    timePeriod: { startDate: startDate }
    notifications: {
      labsOff60: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 60
        thresholdType: 'Actual'
        contactEmails: [ ownerEmail ]
        contactGroups: [ labsOffActionGroupId ]
      }
      coreOff80: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: [ ownerEmail ]
        contactGroups: [ coreOffActionGroupId ]
      }
    }
  }
}

// Cost anomaly alerts are free.
resource anomaly 'Microsoft.CostManagement/scheduledActions@2023-11-01' = {
  name: 'pe-cost-anomaly'
  kind: 'InsightAlert'
  properties: {
    displayName: 'PE cost anomaly'
    status: 'Enabled'
    scope: subscription().id
    viewId: '${subscription().id}/providers/Microsoft.CostManagement/views/ms:DailyAnomalyByResourceGroup'
    schedule: {
      frequency: 'Daily'
      startDate: anomalyStartDate
      endDate: dateTimeAdd(anomalyStartDate, 'P1Y')
    }
    notification: {
      to: [ ownerEmail ]
      subject: 'Pizza Express: unusual Azure cost'
    }
    notificationEmail: ownerEmail
  }
}
