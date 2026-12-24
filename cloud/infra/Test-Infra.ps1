# Local checks for cloud/infra. No Azure sign-in, no modules. Windows PowerShell 5.1. Exit code 1 on any failure.
param([string]$LogDirectory = (Join-Path $env:TEMP 'pe-test-infra'), [switch]$SkipBicep, [switch]$PrintLogic)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$script:failures = 0
$script:checks = 0

function Assert-That([bool]$Condition, [string]$Message) {
    $script:checks++
    if (-not $Condition) { $script:failures++; Write-Output "FAIL: $Message" }
}
function Read-Json([string]$RelativePath) {
    Get-Content -Raw -LiteralPath (Join-Path $root $RelativePath) | ConvertFrom-Json
}

# 1. Every policy file parses, denies, and is loaded by the policy module.
$moduleText = Get-Content -Raw -LiteralPath (Join-Path $root 'modules\policy.bicep')
$policies = @{}
foreach ($file in Get-ChildItem (Join-Path $root 'policies') -Filter *.json) {
    $p = Read-Json "policies\$($file.Name)"
    $policies[$file.BaseName] = $p
    Assert-That ($p.policyRule.then.effect -eq 'deny') "$($file.Name) effect is not deny"
    Assert-That ($p.name -eq "pe-$($file.BaseName)") "$($file.Name) name does not match the file"
    Assert-That ($moduleText.Contains("policies/$($file.Name)")) "$($file.Name) is not loaded by modules/policy.bicep"
}
Assert-That ($policies.Count -eq 15) "expected 15 policy files, found $($policies.Count)"

# 2. The exact logic of every policy (ruling R-C18): mode, effect and each (field, operator, value), with parameters
# resolved. Any change to a rule must be made here too.
function ConvertTo-Text($Value) {
    if ($Value -is [array]) { return '[' + (($Value | ForEach-Object { ConvertTo-Text $_ }) -join ',') + ']' }
    return [System.Convert]::ToString($Value, [System.Globalization.CultureInfo]::InvariantCulture)
}
function Get-Condition($Node, [string]$Path, $Parameters) {
    $names = @($Node.PSObject.Properties.Name)
    foreach ($group in 'allOf', 'anyOf') {
        if ($names -contains $group) {
            $i = 0
            foreach ($child in $Node.$group) { Get-Condition $child "$Path$group.$i/" $Parameters; $i++ }
            return
        }
    }
    if ($names -contains 'not') { Get-Condition $Node.not "${Path}not/" $Parameters; return }
    $parts = foreach ($n in $names) {
        if ($n -eq 'count') { "count $($Node.count.field)"; continue }
        $v = $Node.$n
        if ($v -is [string] -and $v -match "^\[parameters\('(\w+)'\)\]$") { $v = $Parameters.($Matches[1]).defaultValue }
        "$n $(ConvertTo-Text $v)"
    }
    "$Path $($parts -join ' ')"
    if ($names -contains 'count' -and $Node.count.PSObject.Properties.Name -contains 'where') {
        Get-Condition $Node.count.where "${Path}where/" $Parameters
    }
}
function Get-Logic([string]$Name, $Policy) {
    "$Name mode $($Policy.mode) effect $($Policy.policyRule.then.effect)"
    Get-Condition $Policy.policyRule.if "$Name " $Policy.parameters
}
$actual = @(foreach ($name in $policies.Keys | Sort-Object) { Get-Logic $name $policies[$name] })
if ($PrintLogic) { $actual; exit 0 }
$golden = @'
allowed-locations mode All effect deny
allowed-locations allOf.0/ field location exists true
allowed-locations allOf.1/ field location notIn [australiaeast,global]
allowed-resource-types mode Indexed effect deny
allowed-resource-types allOf.0/ field type notIn [Microsoft.Resources/subscriptions/resourceGroups,Microsoft.Authorization/locks,Microsoft.Authorization/roleAssignments,Microsoft.Authorization/policyDefinitions,Microsoft.Authorization/policyAssignments,Microsoft.Consumption/budgets,Microsoft.CostManagement/scheduledActions,Microsoft.Insights/actionGroups,Microsoft.Insights/scheduledQueryRules,Microsoft.Insights/components,Microsoft.AlertsManagement/smartDetectorAlertRules,Microsoft.OperationalInsights/workspaces,Microsoft.Storage/storageAccounts,Microsoft.Web/serverfarms,Microsoft.Web/sites,Microsoft.Communication/communicationServices,Microsoft.Communication/emailServices,Microsoft.Communication/emailServices/domains]
allowed-vm-sizes mode All effect deny
allowed-vm-sizes anyOf.0/allOf.0/ field type equals Microsoft.Compute/virtualMachines
allowed-vm-sizes anyOf.0/allOf.1/ field Microsoft.Compute/virtualMachines/sku.name notIn [Standard_B1ls,Standard_B1s,Standard_B2pts_v2,Standard_B2ats_v2]
allowed-vm-sizes anyOf.1/allOf.0/ field type equals Microsoft.Compute/virtualMachineScaleSets
allowed-vm-sizes anyOf.1/allOf.1/ field Microsoft.Compute/virtualMachineScaleSets/sku.name notIn [Standard_B1ls,Standard_B1s,Standard_B2pts_v2,Standard_B2ats_v2]
deny-defender-sentinel mode All effect deny
deny-defender-sentinel anyOf.0/allOf.0/ field type equals Microsoft.Security/pricings
deny-defender-sentinel anyOf.0/allOf.1/ field Microsoft.Security/pricings/pricingTier notEquals Free
deny-defender-sentinel anyOf.1/ field type equals Microsoft.SecurityInsights/onboardingStates
deny-defender-sentinel anyOf.2/allOf.0/ field type equals Microsoft.Security/defenderForStorageSettings
deny-defender-sentinel anyOf.2/allOf.1/ field Microsoft.Security/defenderForStorageSettings/isEnabled notEquals false
deny-defender-sentinel anyOf.3/allOf.0/ field type equals Microsoft.Security/advancedThreatProtectionSettings
deny-defender-sentinel anyOf.3/allOf.1/ field Microsoft.Security/advancedThreatProtectionSettings/isEnabled notEquals false
deny-expensive-types mode All effect deny
deny-expensive-types allOf.0/ field type in [Microsoft.Network/azureFirewalls,Microsoft.Network/applicationGateways,Microsoft.Network/virtualNetworkGateways,Microsoft.Network/vpnGateways,Microsoft.Network/expressRouteGateways,Microsoft.Network/expressRouteCircuits,Microsoft.Network/expressRoutePorts,Microsoft.Network/virtualWans,Microsoft.Network/virtualHubs,Microsoft.Network/frontDoors,Microsoft.Cdn/profiles,Microsoft.Network/ddosProtectionPlans,Microsoft.Network/natGateways,Microsoft.Network/dnsResolvers,Microsoft.Network/networkSecurityPerimeters]
deny-paid-alerts mode All effect deny
deny-paid-alerts anyOf.0/allOf.0/ field type equals Microsoft.Insights/scheduledQueryRules
deny-paid-alerts anyOf.0/allOf.1/anyOf.0/anyOf.0/ field Microsoft.Insights/scheduledQueryRules/evaluationFrequency exists false
deny-paid-alerts anyOf.0/allOf.1/anyOf.0/anyOf.1/ field Microsoft.Insights/scheduledQueryRules/evaluationFrequency notIn [PT15M,PT30M,PT1H,PT2H,PT3H,PT6H,PT12H,P1D]
deny-paid-alerts anyOf.0/allOf.1/anyOf.1/ count Microsoft.Insights/scheduledQueryRules/criteria.allOf[*].dimensions[*] greater 0
deny-paid-alerts anyOf.0/allOf.1/anyOf.2/ count Microsoft.Insights/scheduledQueryRules/criteria.allOf[*] greater 0
deny-paid-alerts anyOf.0/allOf.1/anyOf.2/where/ field Microsoft.Insights/scheduledQueryRules/criteria.allOf[*].resourceIdColumn exists true
deny-paid-alerts anyOf.1/allOf.0/ field type equals Microsoft.Insights/metricAlerts
deny-paid-alerts anyOf.1/allOf.1/anyOf.0/ field Microsoft.Insights/metricAlerts/evaluationFrequency exists false
deny-paid-alerts anyOf.1/allOf.1/anyOf.1/ field Microsoft.Insights/metricAlerts/evaluationFrequency notIn [PT15M,PT30M,PT1H,PT2H,PT3H,PT6H,PT12H,P1D]
deny-paid-bastion mode All effect deny
deny-paid-bastion allOf.0/ field type equals Microsoft.Network/bastionHosts
deny-paid-bastion allOf.1/ field Microsoft.Network/bastionHosts/sku.name notEquals Developer
deny-paid-containerapps mode All effect deny
deny-paid-containerapps anyOf.0/allOf.0/ field type equals Microsoft.App/managedEnvironments
deny-paid-containerapps anyOf.0/allOf.1/ count Microsoft.App/managedEnvironments/workloadProfiles[*] greater 0
deny-paid-containerapps anyOf.0/allOf.1/where/ field Microsoft.App/managedEnvironments/workloadProfiles[*].workloadProfileType notEquals Consumption
deny-paid-containerapps anyOf.1/ field type equals Microsoft.App/managedEnvironments/maintenanceConfigurations
deny-paid-containerapps anyOf.2/allOf.0/ field type equals Microsoft.Network/privateEndpoints
deny-paid-containerapps anyOf.2/allOf.1/ count Microsoft.Network/privateEndpoints/privateLinkServiceConnections[*] greater 0
deny-paid-containerapps anyOf.2/allOf.1/where/ field Microsoft.Network/privateEndpoints/privateLinkServiceConnections[*].privateLinkServiceId contains /providers/Microsoft.App/managedEnvironments/
deny-paid-containerapps anyOf.3/allOf.0/ field type equals Microsoft.Network/privateEndpoints
deny-paid-containerapps anyOf.3/allOf.1/ count Microsoft.Network/privateEndpoints/manualPrivateLinkServiceConnections[*] greater 0
deny-paid-containerapps anyOf.3/allOf.1/where/ field Microsoft.Network/privateEndpoints/manualPrivateLinkServiceConnections[*].privateLinkServiceId contains /providers/Microsoft.App/managedEnvironments/
deny-paid-functions mode All effect deny
deny-paid-functions anyOf.0/allOf.0/ field type equals Microsoft.Web/serverfarms
deny-paid-functions anyOf.0/allOf.1/ field Microsoft.Web/serverfarms/sku.name notEquals FC1
deny-paid-functions anyOf.1/allOf.0/ field type equals Microsoft.Web/sites
deny-paid-functions anyOf.1/allOf.1/anyOf.0/ field Microsoft.Web/sites/functionAppConfig.scaleAndConcurrency.maximumInstanceCount greater 2
deny-paid-functions anyOf.1/allOf.1/anyOf.1/ field Microsoft.Web/sites/functionAppConfig.scaleAndConcurrency.instanceMemoryMB greater 512
deny-paid-functions anyOf.1/allOf.1/anyOf.2/ count Microsoft.Web/sites/functionAppConfig.scaleAndConcurrency.alwaysReady[*] greater 0
deny-paid-functions anyOf.1/allOf.1/anyOf.3/ field Microsoft.Web/sites/functionAppConfig.scaleAndConcurrency.maximumInstanceCount exists false
deny-paid-functions anyOf.1/allOf.1/anyOf.4/ field Microsoft.Web/sites/functionAppConfig.scaleAndConcurrency.instanceMemoryMB exists false
deny-paid-receivers mode All effect deny
deny-paid-receivers allOf.0/ field type equals Microsoft.Insights/actionGroups
deny-paid-receivers allOf.1/anyOf.0/ count Microsoft.Insights/actionGroups/smsReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.1/ count Microsoft.Insights/actionGroups/voiceReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.2/ count Microsoft.Insights/actionGroups/azureAppPushReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.3/ count Microsoft.Insights/actionGroups/itsmReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.4/ count Microsoft.Insights/actionGroups/automationRunbookReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.5/ count Microsoft.Insights/actionGroups/logicAppReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.6/ count Microsoft.Insights/actionGroups/eventHubReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.7/ count Microsoft.Insights/actionGroups/armRoleReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.8/ count Microsoft.Insights/actionGroups/webhookReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.8/where/ field Microsoft.Insights/actionGroups/webhookReceivers[*].serviceUri notContains /api/EmergencyStop?
deny-paid-receivers allOf.1/anyOf.9/ count Microsoft.Insights/actionGroups/azureFunctionReceivers[*] greater 0
deny-paid-receivers allOf.1/anyOf.9/where/ field Microsoft.Insights/actionGroups/azureFunctionReceivers[*].functionName notEquals EmergencyStop
deny-paid-storage mode All effect deny
deny-paid-storage allOf.0/ field type equals Microsoft.Storage/storageAccounts
deny-paid-storage allOf.1/anyOf.0/ field Microsoft.Storage/storageAccounts/sku.name notEquals Standard_LRS
deny-paid-storage allOf.1/anyOf.1/ field kind notEquals StorageV2
deny-paid-storage allOf.1/anyOf.2/ field Microsoft.Storage/storageAccounts/isSftpEnabled equals true
deny-paid-workspaces mode All effect deny
deny-paid-workspaces anyOf.0/allOf.0/ field type equals Microsoft.OperationalInsights/workspaces
deny-paid-workspaces anyOf.0/allOf.1/anyOf.0/ field Microsoft.OperationalInsights/workspaces/sku.name notEquals PerGB2018
deny-paid-workspaces anyOf.0/allOf.1/anyOf.1/ field Microsoft.OperationalInsights/workspaces/workspaceCapping.dailyQuotaGb exists false
deny-paid-workspaces anyOf.0/allOf.1/anyOf.2/ field Microsoft.OperationalInsights/workspaces/workspaceCapping.dailyQuotaGb lessOrEquals 0
deny-paid-workspaces anyOf.0/allOf.1/anyOf.3/ field Microsoft.OperationalInsights/workspaces/workspaceCapping.dailyQuotaGb greater 0.1
deny-paid-workspaces anyOf.0/allOf.1/anyOf.4/ field Microsoft.OperationalInsights/workspaces/retentionInDays greater 31
deny-paid-workspaces anyOf.0/allOf.1/anyOf.5/ field Microsoft.OperationalInsights/workspaces/retentionInDays less 0
deny-paid-workspaces anyOf.0/allOf.1/anyOf.6/ field Microsoft.OperationalInsights/workspaces/replication.enabled equals true
deny-paid-workspaces anyOf.1/allOf.0/ field type equals Microsoft.OperationalInsights/workspaces/tables
deny-paid-workspaces anyOf.1/allOf.1/anyOf.0/ field name like *_RST
deny-paid-workspaces anyOf.1/allOf.1/anyOf.1/ field name like *_SRCH
deny-paid-workspaces anyOf.1/allOf.1/anyOf.2/allOf.0/ field Microsoft.OperationalInsights/workspaces/tables/plan exists true
deny-paid-workspaces anyOf.1/allOf.1/anyOf.2/allOf.1/ field Microsoft.OperationalInsights/workspaces/tables/plan notEquals Analytics
deny-paid-workspaces anyOf.1/allOf.1/anyOf.3/ field Microsoft.OperationalInsights/workspaces/tables/retentionInDays greater 31
deny-paid-workspaces anyOf.1/allOf.1/anyOf.4/ field Microsoft.OperationalInsights/workspaces/tables/totalRetentionInDays greater 31
deny-premium-disks mode All effect deny
deny-premium-disks anyOf.0/allOf.0/ field type equals Microsoft.Compute/disks
deny-premium-disks anyOf.0/allOf.1/ field Microsoft.Compute/disks/sku.name in [Premium_LRS,Premium_ZRS,PremiumV2_LRS,UltraSSD_LRS]
deny-premium-disks anyOf.1/allOf.0/ field type equals Microsoft.Compute/virtualMachines
deny-premium-disks anyOf.1/allOf.1/ field Microsoft.Compute/virtualMachines/storageProfile.osDisk.managedDisk.storageAccountType in [Premium_LRS,Premium_ZRS,PremiumV2_LRS,UltraSSD_LRS]
deny-premium-disks anyOf.2/allOf.0/ field type equals Microsoft.Compute/virtualMachines
deny-premium-disks anyOf.2/allOf.1/ count Microsoft.Compute/virtualMachines/storageProfile.dataDisks[*] greater 0
deny-premium-disks anyOf.2/allOf.1/where/ field Microsoft.Compute/virtualMachines/storageProfile.dataDisks[*].managedDisk.storageAccountType in [Premium_LRS,Premium_ZRS,PremiumV2_LRS,UltraSSD_LRS]
deny-premium-disks anyOf.3/allOf.0/ field type equals Microsoft.Compute/virtualMachineScaleSets
deny-premium-disks anyOf.3/allOf.1/ field Microsoft.Compute/virtualMachineScaleSets/virtualMachineProfile.storageProfile.osDisk.managedDisk.storageAccountType in [Premium_LRS,Premium_ZRS,PremiumV2_LRS,UltraSSD_LRS]
deny-private-link-traps mode All effect deny
deny-private-link-traps anyOf.0/allOf.0/ field type equals Microsoft.Network/privateEndpoints
deny-private-link-traps anyOf.0/allOf.1/ field Microsoft.Network/privateEndpoints/billingSku exists true
deny-private-link-traps anyOf.0/allOf.2/ field Microsoft.Network/privateEndpoints/billingSku notEquals PayAsYouGo
deny-private-link-traps anyOf.1/allOf.0/ field type equals Microsoft.Network/virtualNetworks/subnets
deny-private-link-traps anyOf.1/allOf.1/ count Microsoft.Network/virtualNetworks/subnets/serviceEndpoints[*] greater 0
deny-private-link-traps anyOf.1/allOf.1/where/ field Microsoft.Network/virtualNetworks/subnets/serviceEndpoints[*].networkIdentifier.id exists true
deny-private-link-traps anyOf.2/allOf.0/ field type equals Microsoft.Network/virtualNetworks
deny-private-link-traps anyOf.2/allOf.1/ count Microsoft.Network/virtualNetworks/subnets[*].serviceEndpoints[*] greater 0
deny-private-link-traps anyOf.2/allOf.1/where/ field Microsoft.Network/virtualNetworks/subnets[*].serviceEndpoints[*].networkIdentifier.id exists true
lab-expiry-tag mode All effect deny
lab-expiry-tag allOf.0/ field type equals Microsoft.Resources/subscriptions/resourceGroups
lab-expiry-tag allOf.1/ field name like rg-pe-lab-*
lab-expiry-tag allOf.2/anyOf.0/ field tags['expires'] exists false
lab-expiry-tag allOf.2/anyOf.1/allOf.0/ field tags['expires'] notMatch ####-##-##T##:##:##Z
lab-expiry-tag allOf.2/anyOf.1/allOf.1/ field tags['expires'] notMatch ####-##-##T##:##Z
lab-expiry-tag allOf.2/anyOf.1/allOf.2/ field tags['expires'] notMatch ####-##-##T##:##:##.###Z
lab-expiry-tag allOf.2/anyOf.1/allOf.3/ field tags['expires'] notMatch ####-##-##T##:##:##.#######Z
'@ -split "`r?`n"
Assert-That ($actual.Count -eq $golden.Count) "policy logic has $($actual.Count) lines, expected $($golden.Count)"
for ($i = 0; $i -lt [Math]::Max($actual.Count, $golden.Count); $i++) {
    if ($actual[$i] -cne $golden[$i]) { Assert-That $false "policy logic differs. Expected: $($golden[$i]) | Actual: $($actual[$i])"; break }
    $script:checks++
}

# No like pattern may hold more than one wildcard.
foreach ($line in $actual) {
    if ($line -cmatch ' (?:notL|l)ike (\S+)') { Assert-That (($Matches[1].Split('*').Count) -le 2) "more than one wildcard: $line" }
}

# The allow-list is exactly commented, and every type the modules deploy is on it (untaggable storage children aside).
$allowed = $policies['allowed-resource-types'].parameters.listOfResourceTypesAllowed.defaultValue
$comments = $policies['allowed-resource-types'].comments
Assert-That ($comments.Count -eq $allowed.Count) 'every allowed type needs a comment'
for ($i = 0; $i -lt $allowed.Count; $i++) { Assert-That ($comments[$i].StartsWith("$($allowed[$i]) - ")) "comment $i does not name $($allowed[$i])" }
$deployed = Get-ChildItem (Join-Path $root 'modules') -Filter *.bicep | ForEach-Object {
    [regex]::Matches((Get-Content -Raw -LiteralPath $_.FullName), "(?m)^resource \w+ '([^@']+)@[^']*' =") | ForEach-Object { $_.Groups[1].Value }
}
foreach ($t in $deployed | Where-Object { $_ -notmatch '/(blobServices|tableServices)(/|$)' } | Sort-Object -Unique) {
    Assert-That ($allowed -contains $t) "deployed type $t is not in the allow-list"
}

# 3. Lab cost files follow the format pe-lab reads.
$costFiles = @(Get-Item (Join-Path $root 'lab-costs.json')) + @(Get-ChildItem (Join-Path $root 'lab-costs') -Filter *.json)
$meterIds = @()
foreach ($file in $costFiles) {
    $c = Get-Content -Raw -LiteralPath $file.FullName | ConvertFrom-Json
    Assert-That (@($c.items).Count -gt 0) "$($file.Name) has no items"
    $names = @($c.items | ForEach-Object { $_.name })
    Assert-That (($names | Sort-Object -Unique).Count -eq $names.Count) "$($file.Name) has duplicate item names"
    foreach ($item in $c.items) {
        $guid = [guid]::Empty
        Assert-That ([guid]::TryParse([string]$item.meterId, [ref]$guid)) "$($file.Name): $($item.name) has no meterId"
        Assert-That ((([double]$item.perHour) + ([double]$item.once)) -gt 0) "$($file.Name): $($item.name) has no quantity"
        $meterIds += [string]$item.meterId
    }
}

# 4. No email address, subscription or tenant id, or key in any file. Meter ids and built-in role ids are public.
$publicIds = $meterIds + @(
    'b24988ac-6180-42a0-ab88-20f7382dd24c', '72fafb9e-0641-4937-9268-a91bfd8191a3', 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b',
    '0a9a7e1f-b9d0-4cc4-a60d-0319b160aaa3', '09976791-48a7-449e-bb21-39d1a415f350')
$files = Get-ChildItem $root -Recurse -File | Where-Object { $_.Name -notmatch '\.local\.' }
foreach ($file in $files) {
    $text = Get-Content -Raw -LiteralPath $file.FullName
    Assert-That (-not ($text -match '[^\x00-\x7F]')) "$($file.Name) is not ASCII"
    $mails = [regex]::Matches($text, '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z]{2,}')
    Assert-That ($mails.Count -eq 0) "$($file.Name) contains an email address"
    foreach ($m in [regex]::Matches($text, '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}')) {
        Assert-That ($publicIds -contains $m.Value.ToLowerInvariant()) "$($file.Name) contains an unexpected GUID"
    }
}

# 5. Every Bicep file and the example parameters compile.
if (-not $SkipBicep) {
    New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
    $bicep = @(Get-ChildItem $root -Recurse -Filter *.bicep) + @(Get-ChildItem $root -Filter guard.example.bicepparam)
    foreach ($file in $bicep) {
        $verb = if ($file.Extension -eq '.bicepparam') { 'build-params' } else { 'build' }
        $log = Join-Path $LogDirectory "$($file.Name).log"
        cmd /c "az bicep $verb --file `"$($file.FullName)`" --stdout > `"$log.out`" 2> `"$log`""
        Assert-That ($LASTEXITCODE -eq 0) "az bicep $verb failed for $($file.Name); see $log"
    }
}

Write-Output "Test-Infra: $($script:checks) checks, $($script:failures) failures"
if ($script:failures -gt 0) { exit 1 }
exit 0
