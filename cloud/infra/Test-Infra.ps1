# Local checks for cloud/infra. No Azure sign-in, no modules. Windows PowerShell 5.1. Exit code 1 on any failure.
param([string]$LogDirectory = (Join-Path $env:TEMP 'pe-test-infra'), [switch]$SkipBicep)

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
function Get-RuleText($Policy) { $Policy.policyRule | ConvertTo-Json -Depth 30 -Compress }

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
Assert-That ($policies.Count -eq 9) "expected 9 policy files, found $($policies.Count)"

# 2. Each denied type or SKU appears where it must.
$expensive = $policies['deny-expensive-types'].parameters.listOfDeniedTypes.defaultValue
foreach ($t in 'Microsoft.Network/azureFirewalls', 'Microsoft.Network/applicationGateways', 'Microsoft.Network/virtualNetworkGateways',
    'Microsoft.Network/vpnGateways', 'Microsoft.Network/expressRouteGateways', 'Microsoft.Network/expressRouteCircuits',
    'Microsoft.Network/frontDoors', 'Microsoft.Cdn/profiles', 'Microsoft.Network/ddosProtectionPlans', 'Microsoft.Network/natGateways',
    'Microsoft.Network/networkSecurityPerimeters') {
    Assert-That ($expensive -contains $t) "deny-expensive-types does not deny $t"
}
$allowed = $policies['allowed-resource-types'].parameters.listOfResourceTypesAllowed.defaultValue
foreach ($t in $expensive) { Assert-That (-not ($allowed -contains $t)) "allow-list contains denied type $t" }
Assert-That ((Get-RuleText $policies['allowed-resource-types']).Contains('notIn')) 'allow-list rule must use notIn'
Assert-That ($policies['allowed-resource-types'].comments.Count -eq $allowed.Count) 'every allowed type needs a comment'

# Every resource type this template deploys into a group must be allowed.
$deployed = Get-ChildItem (Join-Path $root 'modules') -Filter *.bicep | ForEach-Object {
    [regex]::Matches((Get-Content -Raw -LiteralPath $_.FullName), "(?m)^resource \w+ '([^@']+)@[^']*' =") | ForEach-Object { $_.Groups[1].Value }
}
foreach ($t in $deployed | Where-Object { $_ -match '^Microsoft\.(Storage/storageAccounts|Web/|Insights/|OperationalInsights/workspaces|Communication/)' } |
    Where-Object { $_ -notmatch 'blobServices|tableServices' } | Sort-Object -Unique) {
    Assert-That ($allowed -contains $t) "deployed type $t is not in the allow-list"
}

$sizes = $policies['allowed-vm-sizes'].parameters.listOfAllowedSizes.defaultValue
Assert-That (($sizes -join ',') -eq 'Standard_B1ls,Standard_B1s,Standard_B2pts_v2,Standard_B2ats_v2') 'VM size list changed'
$locations = $policies['allowed-locations'].parameters.listOfAllowedLocations.defaultValue
Assert-That (($locations -join ',') -eq 'australiaeast,global') 'location list changed'
foreach ($s in 'Premium_LRS', 'Premium_ZRS', 'PremiumV2_LRS', 'UltraSSD_LRS') {
    Assert-That ($policies['deny-premium-disks'].parameters.listOfDeniedDiskSkus.defaultValue -contains $s) "disk SKU $s is not denied"
}
$expected = @{
    'deny-paid-bastion'       = @('Microsoft.Network/bastionHosts/sku.name', 'Developer', 'notEquals')
    'lab-expiry-tag'          = @('rg-pe-lab-*', "tags[\u0027expires\u0027]", 'notMatch', 'Microsoft.Resources/subscriptions/resourceGroups')
    'deny-paid-containerapps' = @('workloadProfileType', 'Consumption', 'maintenanceConfigurations', 'privateLinkServiceId', 'Microsoft.App/managedEnvironments')
    'deny-private-link-traps' = @('privateEndpoints/billingSku', 'PayAsYouGo', 'networkIdentifier')
}
foreach ($name in $expected.Keys) {
    $text = Get-RuleText $policies[$name]
    foreach ($needle in $expected[$name]) { Assert-That ($text.Contains($needle)) "$name rule lacks $needle" }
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
