<#
.SYNOPSIS
  Runs the full release validation as one script and stops at the first failure.

.DESCRIPTION
  Steps, in order:
    1. build-debug         dotnet build --no-incremental -warnaserror (Debug)
    2. build-release       dotnet build --no-incremental -warnaserror (Release)
    3. tests-debug         Debug tests with coverage collection
    4. coverage-gate       scripts\Check-Coverage.ps1 (default gate 75% line rate)
    5. tests-release       Release tests
    6. package             scripts\Package-PortableRelease.ps1
    7. package-smoke       scripts\Test-PortablePackage.ps1
    8. screenshots         renders the layout screenshots (PE_SCREENSHOT_DIR)

  Each step writes its full output to <LogDirectory>\<NN>-<step>.log. After every
  step <LogDirectory>\summary.txt is rewritten with step, result, duration, test
  counts and coverage. The script exits 1 at the first failed step.

  Never run two WinForms test processes at once; do not run this alongside other tests.

.EXAMPLE
  .\scripts\Validate-Release.ps1
  .\scripts\Validate-Release.ps1 -DebugBuildOnly      # quick check: only step 1
#>
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$LogDirectory = '',
    [string]$ScreenshotDirectory = '',
    # Explicit vstest.console.exe; falls back to VSTEST_CONSOLE_PATH, then the per-user
    # Microsoft.TestPlatform package, then Run-Tests.ps1's own search.
    [string]$VsTestPath = '',
    [double]$MinLineRate = 0.75,
    # Quick self-check: run only the Debug build step.
    [switch]$DebugBuildOnly
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($LogDirectory)) {
    $LogDirectory = Join-Path $RepoRoot ('TestResults\validate-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
if ([string]::IsNullOrWhiteSpace($ScreenshotDirectory)) {
    $ScreenshotDirectory = Join-Path $LogDirectory 'screenshots'
}
$LogDirectory = (New-Item -ItemType Directory -Path $LogDirectory -Force).FullName   # absolute: child scripts change directory

# Toolchain: per-user .NET SDK and global tools (dotnet-coverage) when present.
$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path $userDotnet) {
    $env:DOTNET_ROOT = $userDotnet
    $env:PATH = "$userDotnet;$env:PATH"
}
$dotnetTools = Join-Path $env:USERPROFILE '.dotnet\tools'
if (Test-Path $dotnetTools) {
    $env:PATH = "$dotnetTools;$env:PATH"
}

if ([string]::IsNullOrWhiteSpace($VsTestPath)) {
    if (-not [string]::IsNullOrWhiteSpace($env:VSTEST_CONSOLE_PATH)) {
        $VsTestPath = $env:VSTEST_CONSOLE_PATH
    } else {
        $candidate = Join-Path $env:LOCALAPPDATA 'PizzaExpressDevTools\testplatform\tools\net462\Common7\IDE\Extensions\TestPlatform\vstest.console.exe'
        if (Test-Path $candidate) { $VsTestPath = $candidate }
    }
}

$vsTestArguments = @()
if (-not [string]::IsNullOrWhiteSpace($VsTestPath)) { $vsTestArguments = @('-VsTestPath', $VsTestPath) }

$solution = Join-Path $RepoRoot 'WindowsFormsApplication3.sln'
$scripts = Join-Path $RepoRoot 'scripts'
$results = New-Object System.Collections.ArrayList
$script:stepNumber = 0

function Get-TrxCounts([string]$TrxPath) {
    if (-not (Test-Path $TrxPath)) { return $null }
    [xml]$trx = Get-Content $TrxPath
    $c = $trx.TestRun.ResultSummary.Counters
    return [pscustomobject]@{
        Total  = [int]$c.total
        Passed = [int]$c.passed
        Failed = [int]$c.failed
    }
}

function Write-Summary {
    $lines = New-Object System.Collections.ArrayList
    [void]$lines.Add("Release validation summary ($(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))")
    [void]$lines.Add("RepoRoot: $RepoRoot")
    [void]$lines.Add('')
    [void]$lines.Add(('{0,-16} {1,-6} {2,9}  {3}' -f 'step', 'result', 'seconds', 'details'))
    foreach ($r in $results) {
        [void]$lines.Add(('{0,-16} {1,-6} {2,9}  {3}' -f $r.Step, $r.Result, $r.Seconds, $r.Details))
    }
    Set-Content -Path (Join-Path $LogDirectory 'summary.txt') -Value $lines -Encoding ASCII
}

# Runs one step. The scriptblock returns a details string (or nothing) and must throw on failure.
function Invoke-Step([string]$Name, [scriptblock]$Body) {
    $script:stepNumber++
    $log = Join-Path $LogDirectory ('{0:D2}-{1}.log' -f $script:stepNumber, $Name)
    Write-Host ('[{0}] {1} ...' -f $script:stepNumber, $Name)
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $details = ''
    $failed = $false
    # No step may touch the real %APPDATA%\PizzaExpress data (tests and the package smoke run the app).
    $previousDataDir = $env:PIZZAEXPRESS_DATA_DIR
    $stepDataDir = Join-Path ([System.IO.Path]::GetTempPath()) ('pe-validate-' + [guid]::NewGuid().ToString('N'))
    $env:PIZZAEXPRESS_DATA_DIR = $stepDataDir
    try {
        $global:LASTEXITCODE = 0
        $previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        Set-Content -Path $log -Value @() -Encoding ASCII
        try {
            # Every line is appended to the log as it is produced, so the output survives a throw.
            $output = & $Body *>&1 | ForEach-Object {
                $line = "$_"
                Add-Content -Path $log -Value $line -Encoding ASCII
                $line
            }
        } finally {
            $ErrorActionPreference = $previous
        }
        # The body's last emitted line starting with "DETAILS:" is the step's summary text.
        $detailLine = $output | Where-Object { $_ -like 'DETAILS:*' } | Select-Object -Last 1
        if ($detailLine) { $details = $detailLine.Substring(8).Trim() }
        if ($output | Where-Object { $_ -like 'STEPFAILED:*' }) {
            $failed = $true
            $details = (($output | Where-Object { $_ -like 'STEPFAILED:*' } | Select-Object -Last 1).Substring(11)).Trim()
        }
    } catch {
        $failed = $true
        $details = $_.Exception.Message
        Add-Content -Path $log -Value ("ERROR: " + $details) -Encoding ASCII
    } finally {
        $env:PIZZAEXPRESS_DATA_DIR = $previousDataDir
        Remove-Item -LiteralPath $stepDataDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    $watch.Stop()
    $result = if ($failed) { 'FAIL' } else { 'PASS' }
    [void]$results.Add([pscustomobject]@{
        Step    = $Name
        Result  = $result
        Seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
        Details = $details
    })
    Write-Summary
    Write-Host ('    {0} in {1}s  {2}' -f $result, [math]::Round($watch.Elapsed.TotalSeconds, 1), $details)
    if ($failed) {
        Write-Host "Validation stopped. See $log and $(Join-Path $LogDirectory 'summary.txt')."
        exit 1
    }
}

# Runs a repo script in its own powershell.exe so its $ErrorActionPreference = 'Stop' and the
# stderr lines of the native tools it runs (vstest, dotnet-coverage) cannot abort this script
# (Windows PowerShell 5.1 turns native stderr into a terminating error under redirection).
# stdout and stderr are both emitted as log lines; pass or fail comes from $LASTEXITCODE only.
function Invoke-ChildScript([string]$ScriptPath, [string[]]$ScriptArguments) {
    $psExe = Join-Path $PSHOME 'powershell.exe'
    & $psExe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath @ScriptArguments 2>&1 | ForEach-Object { "$_" }
}

# Helper used inside step bodies: emit STEPFAILED when the last native command failed.
function Assert-ExitCode([string]$What) {
    if ($LASTEXITCODE -ne 0) {
        "STEPFAILED: $What exited with code $LASTEXITCODE"
    }
}

$version = ''
$assemblyInfo = Join-Path $RepoRoot 'WindowsFormsApplication3\Properties\AssemblyInfo.cs'
$m = [regex]::Match((Get-Content $assemblyInfo -Raw), 'AssemblyFileVersion\("(?<v>[^"]+)"\)')
if ($m.Success) {
    $version = $m.Groups['v'].Value
    if ($version.EndsWith('.0')) { $version = $version.Substring(0, $version.Length - 2) }
}
Write-Host "Validating version $version, logs in $LogDirectory"

$debugResults = Join-Path $LogDirectory 'results-debug'
$releaseResults = Join-Path $LogDirectory 'results-release'
$coverageXml = Join-Path $debugResults 'coverage.xml'

# 1
Invoke-Step 'build-debug' {
    & dotnet build $solution --configuration Debug --no-incremental -warnaserror -v minimal
    Assert-ExitCode 'dotnet build (Debug)'
}

if ($DebugBuildOnly) {
    Write-Host "DebugBuildOnly: stopping after the Debug build. Summary: $(Join-Path $LogDirectory 'summary.txt')"
    exit 0
}

# 2
Invoke-Step 'build-release' {
    & dotnet build $solution --configuration Release --no-incremental -warnaserror -v minimal
    Assert-ExitCode 'dotnet build (Release)'
}

# 3
Invoke-Step 'tests-debug' {
    Invoke-ChildScript (Join-Path $scripts 'Run-Tests.ps1') (@('-RepoRoot', $RepoRoot, '-Configuration', 'Debug',
        '-ResultsDirectory', $debugResults, '-LogFileName', 'results.trx',
        '-CollectCoverage', '-CoverageOutput', $coverageXml) + $vsTestArguments)
    Assert-ExitCode 'Run-Tests (Debug, coverage)'
    $counts = Get-TrxCounts (Join-Path $debugResults 'results.trx')
    if ($counts) {
        "DETAILS: tests $($counts.Passed)/$($counts.Total) passed, $($counts.Failed) failed"
        if ($counts.Failed -gt 0) { "STEPFAILED: $($counts.Failed) Debug test(s) failed" }
    }
}

# 4
Invoke-Step 'coverage-gate' {
    $text = Invoke-ChildScript (Join-Path $scripts 'Check-Coverage.ps1') @('-CoverageXml', $coverageXml,
        '-PackageFilter', 'WindowsFormsApplication3', '-MinLineRate', "$MinLineRate")
    $text
    Assert-ExitCode 'Check-Coverage'
    $hit = $text | Where-Object { $_ -match 'Coverage \(.*\):\s*([0-9.]+)%' } | Select-Object -First 1
    if ($hit -and ($hit -match '\):\s*([0-9.]+)%')) {
        "DETAILS: coverage $($Matches[1])% line rate (gate $([math]::Round($MinLineRate * 100, 1))%)"
    }
}

# 5
Invoke-Step 'tests-release' {
    Invoke-ChildScript (Join-Path $scripts 'Run-Tests.ps1') (@('-RepoRoot', $RepoRoot, '-Configuration', 'Release',
        '-ResultsDirectory', $releaseResults, '-LogFileName', 'results.trx') + $vsTestArguments)
    Assert-ExitCode 'Run-Tests (Release)'
    $counts = Get-TrxCounts (Join-Path $releaseResults 'results.trx')
    if ($counts) {
        "DETAILS: tests $($counts.Passed)/$($counts.Total) passed, $($counts.Failed) failed"
        if ($counts.Failed -gt 0) { "STEPFAILED: $($counts.Failed) Release test(s) failed" }
    }
}

# 6
Invoke-Step 'package' {
    Invoke-ChildScript (Join-Path $scripts 'Package-PortableRelease.ps1') @('-RepoRoot', $RepoRoot, '-Configuration', 'Release')
    Assert-ExitCode 'Package-PortableRelease'
}

# 7
Invoke-Step 'package-smoke' {
    $zip = Join-Path $RepoRoot "artifacts\PizzaExpress-$version-portable.zip"
    if (-not (Test-Path $zip)) { throw "Portable package not found: $zip" }
    Invoke-ChildScript (Join-Path $scripts 'Test-PortablePackage.ps1') @('-PackagePath', $zip)
    Assert-ExitCode 'Test-PortablePackage'
    "DETAILS: $zip"
}

# 8
Invoke-Step 'screenshots' {
    New-Item -ItemType Directory -Path $ScreenshotDirectory -Force | Out-Null
    $previousDir = $env:PE_SCREENSHOT_DIR
    $env:PE_SCREENSHOT_DIR = $ScreenshotDirectory
    try {
        Invoke-ChildScript (Join-Path $scripts 'Run-Tests.ps1') (@('-RepoRoot', $RepoRoot, '-Configuration', 'Debug',
            '-ResultsDirectory', (Join-Path $LogDirectory 'results-screenshots'), '-LogFileName', 'results.trx',
            '-TestCaseFilter', 'FullyQualifiedName~Screenshots_AreWrittenWhenDirectoryIsSet') + $vsTestArguments)
        Assert-ExitCode 'Run-Tests (screenshots)'
    } finally {
        $env:PE_SCREENSHOT_DIR = $previousDir
    }
    $files = Get-ChildItem -Path $ScreenshotDirectory -Filter '*.png' -ErrorAction SilentlyContinue
    foreach ($f in $files) { "Screenshot: $($f.FullName)" }
    if (-not $files) { "STEPFAILED: no screenshots were written to $ScreenshotDirectory" }
    else { "DETAILS: $(@($files).Count) png files in $ScreenshotDirectory" }
}

Write-Host "All validation steps passed. Summary: $(Join-Path $LogDirectory 'summary.txt')"
exit 0
