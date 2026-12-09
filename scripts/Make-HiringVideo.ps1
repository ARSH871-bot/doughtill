<#
.SYNOPSIS
  One command for the "How I built it" hiring video (about 6:45): measure facts, render narration and diagrams, compose, check.

.DESCRIPTION
  Never starts the app and never takes mouse or keyboard input. Steps:
    1. builds tools\DemoDriver (log)
    2. measures the seven facts shown in the video (version, tests, coverage, gate, checks, upgrades, minsize) for the
       build in the footage (the version in the demo run's window title) and writes facts.json and facts-check.txt;
       refuses to build when a fact cannot be measured or its source is another build (Release exe version, validation
       summary package, source version or upgrades differ from the recorded build)
    3. scans every narration, card and diagram text for protected details and AI tool names; checks that captions fit
    4. DemoDriver --mode hiring: narration WAVs, diagram PNGs, timeline.json (computed) and segments.json
    5. composes one 1920x1080 30 fps H.264 video: cards, diagrams, real-time clips of the clean demo capture
       (cut with -ss/-t, then the last frame is held when the narration is longer; never slowed or sped up),
       captions in the 120 px band, narration mixed from the WAVs
    6. SRT, chapters, narration script, two 4x4 contact sheets, ffprobe and volume checks, then the verdict

  Output (artifacts\demo\<yyyyMMdd-HHmm>-hiring\):
    PizzaExpress-how-I-built-it-Arsh.mp4          narrated, captions
    PizzaExpress-how-I-built-it-Arsh-silent.mp4   captions, no audio stream
    PizzaExpress-how-I-built-it-Arsh.srt, chapters.txt, narration-script.md, contact-sheet.png, contact-sheet-2.png
    facts.json, facts-check.txt, verdict.txt, timeline.json, segments.json, logs, compose\ (work files)

  The demo run folder is read-only input (raw.mkv, timeline.json, driver.log); the script refuses an output folder equal
  to, inside, or above it.

  Prints HIRING VIDEO GOOD or HIRING VIDEO NOT GOOD: <reasons> and exits 1 when not good.
  Not good = total outside 5:00-7:00, a scene outside +-30% of its target, a fact that is not PASS, dead air above
  2.5 s, banned text, a caption that needs more than 2 lines, or an SRT that does not match the timeline.

.PARAMETER DemoRun
  Folder of the clean demo recording (default artifacts\demo\20261209-0902): raw.mkv, timeline.json, driver.log.
.PARAMETER Voice
  Windows voice (default Microsoft David Desktop, rate -1, the same as the demo).
.PARAMETER NoVoice
  No text-to-speech: estimated line lengths, silent mp4 only.
.PARAMETER SelfTest
  Runs the script's own checks and exits (no build, no ffmpeg).

.EXAMPLE
  .\scripts\Make-HiringVideo.ps1
#>
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [string]$DemoRun = 'artifacts\demo\20261209-0902',
    [string]$OutDir = '',
    [string]$Voice = 'Microsoft David Desktop',
    [switch]$NoVoice,
    [string]$FfmpegPath = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

$GoodMinSeconds = 300.0        # 5:00
$GoodMaxSeconds = 420.0        # 7:00
$SceneRatioMin = 0.70
$SceneRatioMax = 1.30
$DeadAirLimit = 2.5
$CaptionFontSize = 40
$CaptionMaxWidth = 1760
$CardMaxWidth = 1700
$VoiceRate = -1
$FactKeys = @('version', 'tests', 'coverage', 'gate', 'checks', 'upgrades', 'minsize')
$BaseName = 'PizzaExpress-how-I-built-it-Arsh'

# Shared helpers (also used by Record-Demo.ps1); defines $inv and $MinChapterSeconds.
. (Join-Path $PSScriptRoot 'DemoVideo.Common.ps1')

# ---------------------------------------------------------------- measuring

function Measure-DemoChecks([string]$logText) {
    # The last "assertions so far: N PASS, 0 FAIL" of the demo run's driver.log; throws when it reports a FAIL.
    $found = [regex]::Matches($logText, 'assertions so far: (\d+) PASS, (\d+) FAIL')
    if ($found.Count -eq 0) { throw 'driver.log has no "assertions so far: N PASS, M FAIL" line.' }
    $last = $found[$found.Count - 1]
    if ([int]$last.Groups[2].Value -gt 0) { throw ('driver.log reports ' + $last.Groups[2].Value + ' assertion FAIL.') }
    return [int]$last.Groups[1].Value
}

function Measure-RecordedVersion([string]$logText) {
    # The version of the build in the footage: the app's window title in the demo run's driver.log ("main window found:
    # '... v2.82.0.0'"). Every launch of the run must show the same version. Returns X.Y.Z.
    $found = [regex]::Matches($logText, "main window found: '[^'\r\n]*?\bv(\d+\.\d+\.\d+)(?:\.\d+)?'")
    if ($found.Count -eq 0) { throw 'driver.log has no "main window found: ''... vX.Y.Z''" line, so the recorded version is unknown.' }
    $versions = @($found | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    if ($versions.Count -gt 1) { throw ('driver.log shows more than one app version (' + ($versions -join ', ') + '), so the recorded build is unclear.') }
    return $versions[0]
}

function Get-SourceVersion([string]$assemblyInfoText) {
    # X.Y.Z of the [assembly: AssemblyFileVersion("X.Y.Z.W")] line; a commented-out line does not count.
    $m = [regex]::Match($assemblyInfoText, '(?m)^\s*\[assembly:\s*AssemblyFileVersion\("(\d+\.\d+\.\d+)(?:\.\d+)?"\)\]')
    if (-not $m.Success) { throw 'No [assembly: AssemblyFileVersion("X.Y.Z.W")] line in AssemblyInfo.cs.' }
    return $m.Groups[1].Value
}

function Assert-SameBuild([string]$recorded, [string]$other, [string]$what) {
    # Throws unless $what belongs to the build in the footage: a fact from another build is refused, never mixed in.
    if ([string]::IsNullOrEmpty($other)) { throw ($what + ' does not say which version it is, so it cannot be matched to the footage (' + $recorded + ').') }
    if ($other -ne $recorded) {
        throw ($what + ' is version ' + $other + ', but the footage shows ' + $recorded + '. Every fact must describe the recorded build: ' +
            're-validate or rebuild that build, or record a new demo.')
    }
}

function Get-MigrationNames([string]$migratorText) {
    # Sorted names of the schema upgrades in the migrator source: new Migration("0001_Name", ...).
    return @([regex]::Matches($migratorText, 'new Migration\("(\d{4}_[A-Za-z0-9]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
}

function Get-ExeMigrationNames([string]$exePath) {
    # Sorted names of the schema upgrades compiled into the app exe (its string literals are UTF-16, at an even or an odd
    # byte offset), so the count can be matched to the build that was recorded.
    if (-not (Test-Path $exePath)) { throw "Release app not found: $exePath (build the Release solution first)." }
    $bytes = [System.IO.File]::ReadAllBytes($exePath)
    $names = @()
    foreach ($offset in 0, 1) {
        $text = [System.Text.Encoding]::Unicode.GetString($bytes, $offset, $bytes.Length - $offset)
        foreach ($m in [regex]::Matches($text, '(?<![A-Za-z0-9_])\d{4}_[A-Za-z][A-Za-z0-9]*')) { $names += $m.Value }
    }
    return @($names | Sort-Object -Unique)
}

function Assert-SameUpgrades([string[]]$sourceNames, [string[]]$exeNames) {
    $onlySource = @($sourceNames | Where-Object { $exeNames -notcontains $_ })
    $onlyExe = @($exeNames | Where-Object { $sourceNames -notcontains $_ })
    if ($onlySource.Count -gt 0 -or $onlyExe.Count -gt 0) {
        throw ('The Release app exe holds ' + $exeNames.Count + ' upgrades and the source ' + $sourceNames.Count + ' (only in the source: ' + ($onlySource -join ', ') +
            '; only in the exe: ' + ($onlyExe -join ', ') + '), so the source is not the recorded build.')
    }
}

function Measure-SchemaUpgrades([string]$migratorText) {
    # One entry per schema upgrade: new Migration("0001_Name", ...) in the migrator's list.
    $found = [regex]::Matches($migratorText, 'new Migration\("\d{4}_')
    if ($found.Count -eq 0) { throw 'No schema upgrades (new Migration("0001_...")) found in the migrator.' }
    return $found.Count
}

function Measure-MinSize([string]$layoutText) {
    # The form's own minimum size: MinimumSize = new Size(ScaleToDpi(W), ScaleToDpi(H)) at the start of a line.
    $m = [regex]::Match($layoutText, '(?m)^\s*MinimumSize\s*=\s*new Size\(ScaleToDpi\((\d+)\),\s*ScaleToDpi\((\d+)\)\)')
    if (-not $m.Success) { throw 'No "MinimumSize = new Size(ScaleToDpi(W), ScaleToDpi(H))" found in the layout code.' }
    return ($m.Groups[1].Value + 'x' + $m.Groups[2].Value)
}

function Get-HiringFacts([string]$repoRoot, [string]$demoRun) {
    # The seven measured facts as strings, all describing the build in the footage. The recorded version is the app's
    # window title in the demo run's driver.log. A source from another build is refused (FAIL), never mixed in: the
    # Release exe must have the recorded version, the validation summary must name that version's package, and the
    # source (upgrades, minsize) must carry that version, with the same upgrades compiled into the Release exe.
    # A fact that cannot be measured or does not match is $null; every attempt is recorded in $script:HiringFactRows
    # (Key, Value, Source, Status, Note) and the recorded version in $script:HiringRecordedVersion, for facts-check.txt.
    $facts = @{}
    $rows = @()
    $app = Join-Path $repoRoot 'WindowsFormsApplication3'
    $exePath = Join-Path $app 'bin\Release\net48\WindowsFormsApplication3.exe'
    $logText = $null
    $recorded = $null
    $recordedError = ''
    try {
        $logText = [System.IO.File]::ReadAllText((Join-Path $demoRun 'driver.log'), [System.Text.Encoding]::UTF8)
        $recorded = Measure-RecordedVersion $logText
    }
    catch { $recordedError = $_.Exception.Message }
    $script:HiringRecordedVersion = $recorded
    $summary = $null
    $summaryError = ''
    try { $summary = Read-ValidationSummary $repoRoot } catch { $summaryError = $_.Exception.Message }

    $needRecorded = { if ($null -eq $recorded) { throw ('the recorded version is unknown: ' + $recordedError) } }
    $sameSummary = {
        & $needRecorded
        if ($null -eq $summary) { throw $summaryError }
        Assert-SameBuild $recorded $summary.Package ('The package in validation summary ' + (Split-Path (Split-Path $summary.Source -Parent) -Leaf))
    }
    $sameSource = {
        & $needRecorded
        Assert-SameBuild $recorded (Get-SourceVersion (Get-Content (Join-Path $app 'Properties\AssemblyInfo.cs') -Raw -ErrorAction Stop)) 'The source (AssemblyInfo.cs)'
    }

    $defs = @(
        @{ Key = 'version'; Source = 'app window title in the demo run driver.log (the recorded build); the Release exe must have the same version'
           Get = { & $needRecorded; Assert-SameBuild $recorded (Get-AppVersion $repoRoot) 'The Release app exe'; $recorded }; Pattern = '^\d+\.\d+\.\d+$' },
        @{ Key = 'tests'; Source = 'newest TestResults\validate-*\summary.txt (all 8 steps PASS, package of the recorded version), tests-debug passed count'
           Get = { & $sameSummary; [string]$summary.Tests }; Pattern = '^\d+$' },
        @{ Key = 'coverage'; Source = 'same summary.txt (same rule), coverage-gate line rate'
           Get = { & $sameSummary; [string]$summary.Coverage }; Pattern = '^\d+(\.\d+)?$' },
        @{ Key = 'gate'; Source = 'same summary.txt (same rule), coverage-gate threshold'
           Get = { & $sameSummary; [string]$summary.Gate }; Pattern = '^\d+$' },
        @{ Key = 'checks'; Source = 'demo run driver.log, last "assertions so far: N PASS, 0 FAIL"'
           Get = { if ($null -eq $logText) { throw $recordedError }; [string](Measure-DemoChecks $logText) }; Pattern = '^\d+$' },
        @{ Key = 'upgrades'; Source = 'new Migration entries in WindowsFormsApplication3\Infrastructure\DatabaseMigrator.cs (source of the recorded version, same upgrades in the Release exe)'
           Get = {
               & $sameSource
               $migrator = Get-Content (Join-Path $app 'Infrastructure\DatabaseMigrator.cs') -Raw -ErrorAction Stop
               $count = Measure-SchemaUpgrades $migrator
               Assert-SameUpgrades (Get-MigrationNames $migrator) (Get-ExeMigrationNames $exePath)
               [string]$count
           }; Pattern = '^\d+$' },
        @{ Key = 'minsize'; Source = 'MinimumSize in WindowsFormsApplication3\Form1.Layout.cs (source of the recorded version)'
           Get = { & $sameSource; Measure-MinSize (Get-Content (Join-Path $app 'Form1.Layout.cs') -Raw -ErrorAction Stop) }; Pattern = '^\d+x\d+$' }
    )
    foreach ($d in $defs) {
        $value = $null
        $status = 'FAIL'
        $note = ''
        try {
            $value = [string](& $d.Get)
            if ($value -match $d.Pattern) { $status = 'PASS' } else { $note = "value '$value' does not look right"; $value = $null }
        }
        catch { $note = $_.Exception.Message }
        $facts[$d.Key] = $value
        $rows += , @{ Key = $d.Key; Value = $value; Source = $d.Source; Status = $status; Note = $note }
    }
    $script:HiringFactRows = $rows
    return $facts
}

function Format-FactsCheck($rows, [string]$recorded) {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("Facts measured at compose time (every number in the video comes from here)`r`n")
    $shown = if ([string]::IsNullOrEmpty($recorded)) { '(unknown)' } else { $recorded }
    [void]$sb.Append("Recorded build: " + $shown + " (the app window title in the demo run's driver.log). Every fact must describe this`r`n")
    [void]$sb.Append("build: a Release exe, validation summary package or source version of another build is refused, never mixed in.`r`n`r`n")
    foreach ($r in $rows) {
        $v = if ($null -eq $r.Value) { '(not measured)' } else { $r.Value }
        [void]$sb.Append(($r.Status.PadRight(5)) + ' ' + ($r.Key.PadRight(9)) + ' ' + ($v.PadRight(10)) + ' ' + $r.Source)
        if ($r.Note) { [void]$sb.Append(' [' + $r.Note + ']') }
        [void]$sb.Append("`r`n")
    }
    $bad = @($rows | Where-Object { $_.Status -ne 'PASS' })
    [void]$sb.Append("`r`n" + $(if ($bad.Count -eq 0) { 'ALL PASS' } else { 'FAILED: ' + (($bad | ForEach-Object { $_.Key }) -join ', ') }) + "`r`n")
    return $sb.ToString()
}

# ---------------------------------------------------------------- text checks

function Test-BannedText([string[]]$texts) {
    # Returns one string per hit (empty when clean). Whole words that name an AI tool or a protected detail, code-style
    # names (case-sensitive, so plain "service" passes), file extensions and paths.
    $hits = @()
    foreach ($t in $texts) {
        if ([string]::IsNullOrEmpty($t)) { continue }
        foreach ($m in [regex]::Matches($t, '(?i)\b(Claude|Anthropic|Copilot|ChatGPT|GPT|AI|PBKDF2|iterations?|Form1)\b')) {
            $hits += ("'" + $m.Value + "' in: " + $t)
        }
        foreach ($m in [regex]::Matches($t, '\b[A-Za-z]+(Service|Repository|Mapper|Builder)\b')) {
            $hits += ("code-style name '" + $m.Value + "' in: " + $t)
        }
        foreach ($m in [regex]::Matches($t, '(?i)(\.cs\b|orders\.db|:\\)')) {
            $hits += ("'" + $m.Value + "' in: " + $t)
        }
    }
    return $hits
}

function Test-CaptionsFit($lines, $measure, [int]$maxWidth) {
    # One string per caption that cannot be wrapped into 2 lines inside $maxWidth px.
    $bad = @()
    foreach ($l in $lines) {
        try { $null = Get-WrappedCaption ([string]$l.text) $measure $maxWidth }
        catch { $bad += ([string]$l.id + ': ' + [string]$l.text) }
    }
    return $bad
}

function Get-CardSizes([string[]]$texts, [int[]]$preferred, [int]$maxWidth) {
    # Largest font size per card line that keeps the line inside $maxWidth (the bold first line measured 12% wider);
    # the lines after the first share one size so a list looks even. Throws below 28 px.
    $sizes = @()
    for ($i = 0; $i -lt $texts.Count; $i++) {
        $size = $preferred[$i]
        $factor = if ($i -eq 0 -and $texts.Count -gt 1) { 1.12 } else { 1.0 }
        while ($size -ge 28) {
            $w = (& (New-Measurer $size) $texts[$i]) * $factor
            if ($w -le $maxWidth) { break }
            $size -= 2
        }
        if ($size -lt 28) { throw ('Card line does not fit at 28 px: ' + $texts[$i]) }
        $sizes += $size
    }
    if ($sizes.Count -gt 2) {
        $rest = ($sizes[1..($sizes.Count - 1)] | Measure-Object -Minimum).Minimum
        for ($i = 1; $i -lt $sizes.Count; $i++) { $sizes[$i] = $rest }
    }
    return , [int[]]$sizes
}

function Test-OutDirSafe([string]$outDir, [string]$demoRunDir) {
    # False when the output folder is the demo run folder, inside it, or above it.
    $o = [System.IO.Path]::GetFullPath($outDir).TrimEnd('\') + '\'
    $d = [System.IO.Path]::GetFullPath($demoRunDir).TrimEnd('\') + '\'
    if ($o.StartsWith($d, [System.StringComparison]::OrdinalIgnoreCase)) { return $false }
    if ($d.StartsWith($o, [System.StringComparison]::OrdinalIgnoreCase)) { return $false }
    return $true
}

function Get-LongestGap($lines, [double]$total) {
    # Longest stretch without narration: lead-in, between lines, tail.
    $prev = 0.0
    $max = 0.0
    foreach ($l in ($lines | Sort-Object { [double]$_.start })) {
        $gap = [double]$l.start - $prev
        if ($gap -gt $max) { $max = $gap }
        $prev = [double]$l.audioEnd
    }
    $tail = $total - $prev
    if ($tail -gt $max) { $max = $tail }
    return $max
}

function Split-CaptionLines([string[]]$parts, [string]$composeDir) {
    # drawtext aligns the lines of one text file to the left of a centred block. A two-line caption becomes two drawtext
    # parts, each line centred on its own, at the same vertical position the one-block caption had (ink centred in the band).
    $out = @()
    foreach ($part in $parts) {
        $m = [regex]::Match($part, 'textfile=compose/(cap-\d+)\.txt')
        $file = if ($m.Success) { Join-Path $composeDir ($m.Groups[1].Value + '.txt') } else { $null }
        $text = if ($file -and (Test-Path $file)) { [System.IO.File]::ReadAllText($file) } else { '' }
        if ($text.Contains("`n")) {
            $rows = @($text.Split("`n") | ForEach-Object { $_.TrimEnd("`r") })
            $y = @('972', '1031')
            for ($i = 0; $i -lt $rows.Count -and $i -lt 2; $i++) {
                $name = $m.Groups[1].Value + '-' + [char](97 + $i)
                Write-TextFile (Join-Path $composeDir ($name + '.txt')) $rows[$i]
                $out += $part.Replace('compose/' + $m.Groups[1].Value + '.txt', 'compose/' + $name + '.txt').Replace('y=960+(120-text_h)/2', 'y=' + $y[$i])
            }
        }
        else { $out += $part }
    }
    return $out
}
function Select-SheetSegments($segments, $lines, [int]$max) {
    # At most $max segments for one sheet, every scene kept: while there are too many, drop the middle segment of the scene
    # that has the most (a later diagram step before a scene's only picture).
    $items = @()
    foreach ($s in $segments) {
        $near = $lines | Sort-Object { [math]::Abs([double]$_.start - [double]$s.start) } | Select-Object -First 1
        $items += , @{ Seg = $s; Scene = [int]$near.scene }
    }
    while ($items.Count -gt $max) {
        $biggest = $items | Group-Object { $_.Scene } | Sort-Object Count -Descending | Select-Object -First 1
        $idx = @(0..($items.Count - 1) | Where-Object { $items[$_].Scene -eq [int]$biggest.Name })
        $drop = $idx[[int][math]::Floor($idx.Count / 2)]
        $keep = @()
        for ($i = 0; $i -lt $items.Count; $i++) { if ($i -ne $drop) { $keep += , $items[$i] } }
        $items = $keep
    }
    return @($items | ForEach-Object { $_.Seg })
}
# ---------------------------------------------------------------- self test

function Invoke-SelfTest([string]$repoRoot) {
    $script:pass = 0
    $script:fail = 0
    function Check([string]$name, [scriptblock]$body) {
        $ok = $false
        $detail = ''
        try { $r = & $body; $ok = [bool]$r } catch { $detail = $_.Exception.Message }
        if ($ok) { $script:pass++; Write-Host ('PASS ' + $name) }
        else { $script:fail++; Write-Host ('FAIL ' + $name + ' ' + $detail) }
    }
    function Throws([scriptblock]$body, [string]$fragment) {
        try { & $body | Out-Null; return $false } catch { return ($_.Exception.Message -like ('*' + $fragment + '*')) }
    }
    $demoRunDir = Join-Path $repoRoot 'artifacts\demo\20261209-0902'
    Check 'Measure-DemoChecks reads the last PASS count' { (Measure-DemoChecks "x`nINFO assertions so far: 100 PASS, 0 FAIL`nINFO assertions so far: 105 PASS, 0 FAIL") -eq 105 }
    Check 'Measure-DemoChecks throws on a FAIL' { Throws { Measure-DemoChecks 'INFO assertions so far: 104 PASS, 1 FAIL' } 'assertion FAIL' }
    Check 'Measure-DemoChecks throws without a summary line' { Throws { Measure-DemoChecks 'nothing here' } 'no "assertions so far' }
    Check 'Measure-SchemaUpgrades counts the real migrator' { (Measure-SchemaUpgrades (Get-Content (Join-Path $repoRoot 'WindowsFormsApplication3\Infrastructure\DatabaseMigrator.cs') -Raw)) -eq 7 }
    Check 'Measure-MinSize reads the real layout' { (Measure-MinSize (Get-Content (Join-Path $repoRoot 'WindowsFormsApplication3\Form1.Layout.cs') -Raw)) -eq '1000x640' }
    Check 'Measure-MinSize ignores a button minimum' { Throws { Measure-MinSize '    btn.MinimumSize = new Size(ScaleToDpi(80), ScaleToDpi(30));' } 'No "MinimumSize' }
    Check 'Test-BannedText finds Claude' { @(Test-BannedText @('Built with Claude')).Count -ge 1 }
    Check 'Test-BannedText finds Form1' { @(Test-BannedText @('the form1 screen')).Count -ge 1 }
    Check 'Test-BannedText finds MoneyTruthService' { @(Test-BannedText @('uses MoneyTruthService here')).Count -ge 1 }
    Check 'Test-BannedText finds .cs, orders.db and a drive path' { @(Test-BannedText @('open Cart.cs', 'the orders.db file', 'C:\Users\x')).Count -ge 3 }
    Check 'Test-BannedText finds AI and PBKDF2 as whole words' { @(Test-BannedText @('an AI tool', 'PBKDF2 hash', 'ten iterations')).Count -ge 3 }
    Check 'Test-BannedText passes clean text' { @(Test-BannedText @('I check every release', 'a point-of-sale service', 'Mail and again, a said rain')).Count -eq 0 }
    Check 'Test-CaptionsFit flags a 3-line caption' {
        $m = New-Measurer 40
        $long = (@('alpha beta gamma delta epsilon zeta eta theta iota kappa lambda') * 6) -join ' '
        @(Test-CaptionsFit @(@{ id = 'x-01'; text = $long }) $m 1760).Count -eq 1
    }
    Check 'Test-CaptionsFit passes a short caption' {
        $m = New-Measurer 40
        @(Test-CaptionsFit @(@{ id = 'x-01'; text = 'A short caption.' }) $m 1760).Count -eq 0
    }
    Check 'Test-OutDirSafe refuses the demo folder, inside it and above it' {
        (-not (Test-OutDirSafe 'C:\a\demo\run1' 'C:\a\demo\run1')) -and (-not (Test-OutDirSafe 'C:\a\demo\run1\x' 'C:\a\demo\run1')) -and (-not (Test-OutDirSafe 'C:\a\demo' 'C:\a\demo\run1'))
    }
    Check 'Test-OutDirSafe accepts a sibling folder' { (Test-OutDirSafe 'C:\a\demo\run1-hiring' 'C:\a\demo\run1') }
    Check 'Get-LongestGap finds the longest stretch' {
        $ls = @(@{ start = 0.6; audioEnd = 3.0 }, @{ start = 3.5; audioEnd = 7.0 })
        [math]::Abs((Get-LongestGap $ls 10.0) - 3.0) -lt 0.001
    }
    Check 'Split-CaptionLines centres each line of a two-line caption' {
        $dir = Join-Path ([System.IO.Path]::GetTempPath()) ('hiring-caps-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $dir | Out-Null
        try {
            Write-TextFile (Join-Path $dir 'cap-01.txt') "one line"
            Write-TextFile (Join-Path $dir 'cap-02.txt') "first row`nsecond row, longer"
            $one = "drawtext=textfile=compose/cap-01.txt:x=(w-text_w)/2:y=960+(120-text_h)/2"
            $two = "drawtext=textfile=compose/cap-02.txt:x=(w-text_w)/2:y=960+(120-text_h)/2"
            $r = @(Split-CaptionLines @($one, $two) $dir)
            ($r.Count -eq 3) -and ($r[0] -eq $one) -and ($r[1] -like '*cap-02-a.txt*y=972*') -and ($r[2] -like '*cap-02-b.txt*y=1031*') -and
                ((Get-Content (Join-Path $dir 'cap-02-b.txt') -Raw) -eq 'second row, longer')
        }
        finally { Remove-Item $dir -Recurse -Force }
    }
    Check 'Select-SheetSegments keeps every scene when it must drop segments' {
        $segs = @(); $ls = @()
        $sceneOf = @(0, 1, 1, 1, 1, 1, 2, 3, 3)
        for ($i = 0; $i -lt $sceneOf.Count; $i++) { $segs += , (New-Object psobject -Property @{ start = [double]$i }); $ls += , (New-Object psobject -Property @{ start = [double]$i; scene = $sceneOf[$i] }) }
        $pick = @(Select-SheetSegments $segs $ls 6)
        $scenes = @($pick | ForEach-Object { $st = [double]$_.start; $sceneOf[[int]$st] } | Sort-Object -Unique)
        ($pick.Count -eq 6) -and ($scenes.Count -eq 4)
    }
    Check 'Get-CardSizes shrinks a long first line and unifies the list' {
        $s = Get-CardSizes @('Pizza Express NZ POS - How I built it that goes on and on and on for a long while', 'short', 'a much longer second line of the list') @(84, 48, 48) 1700
        ($s[0] -lt 84) -and ($s[1] -eq $s[2])
    }
    $head = "Release validation summary`r`n`r`nstep             result   seconds  details`r`n"
    $four = $head + "build-debug      PASS         2.2  `r`nbuild-release    PASS         2.3  `r`ntests-debug      PASS       434.4  tests 875/875 passed, 0 failed`r`ncoverage-gate    PASS         0.8  coverage 96.6% line rate (gate 75%)`r`n"
    function New-SummaryText([string]$packageDetail) {
        return $four + "tests-release    PASS       434.7  tests 875/875 passed, 0 failed`r`npackage          PASS           3  `r`npackage-smoke    PASS         9.9  " + $packageDetail + "`r`nscreenshots      PASS         6.6  4 png files`r`n"
    }
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('hiring-selftest-' + [guid]::NewGuid().ToString('N'))
    try {
        $d = Join-Path $tmp 'TestResults\validate-x'
        New-Item -ItemType Directory -Path $d -Force | Out-Null
        Set-Content -Path (Join-Path $d 'summary.txt') -Value $four
        Check 'Read-ValidationSummary throws on a 4-step summary' { Throws { Read-ValidationSummary $tmp } 'are missing' }
        Check 'Get-HiringFacts marks tests FAIL (no throw) on a 4-step summary' {
            $null = Get-HiringFacts $tmp $demoRunDir
            $rows = $script:HiringFactRows
            ($rows.Count -eq 7) -and (@($rows | Where-Object { $_.Key -eq 'tests' })[0].Status -eq 'FAIL') -and (@($rows | Where-Object { $_.Key -eq 'checks' })[0].Status -eq 'PASS')
        }
        Set-Content -Path (Join-Path $d 'summary.txt') -Value (New-SummaryText 'C:\x\artifacts\PizzaExpress-2.82.0-portable.zip')
        Check 'Read-ValidationSummary accepts an 8-step summary and reports its package version' {
            $s = Read-ValidationSummary $tmp; $s.Tests -eq '875' -and $s.Coverage -eq '96.6' -and $s.Gate -eq '75' -and $s.Package -eq '2.82.0'
        }
        Set-Content -Path (Join-Path $d 'summary.txt') -Value (New-SummaryText 'C:\x\artifacts\package.zip')
        Check 'Read-ValidationSummary reports no package version when the smoke line names none' { $s = Read-ValidationSummary $tmp; ($null -eq $s.Package) -and $s.Tests -eq '875' }
    }
    finally { if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force } }

    # ---- the recorded build (I1): facts must describe the build in the footage, never today's tree
    $dash = [string][char]0x2014
    Check 'Measure-RecordedVersion reads the app window title' {
        (Measure-RecordedVersion ("x`nINFO    main window found: 'Pizza Express New Zealand  " + $dash + "  v2.82.0.0' (pid 1)`nINFO    main window found: 'Pizza Express New Zealand  " + $dash + "  v2.82.0.0' (pid 2)")) -eq '2.82.0'
    }
    Check 'Measure-RecordedVersion throws when two launches show different versions' { Throws { Measure-RecordedVersion "main window found: 'P - v2.82.0.0' (pid 1)`nmain window found: 'P - v2.83.0.0' (pid 2)" } 'more than one app version' }
    Check 'Measure-RecordedVersion throws without a window title' { Throws { Measure-RecordedVersion 'nothing here' } 'recorded version is unknown' }
    Check 'Measure-RecordedVersion reads the real demo run as 2.82.0' { (Measure-RecordedVersion ([System.IO.File]::ReadAllText((Join-Path $demoRunDir 'driver.log'), [System.Text.Encoding]::UTF8))) -eq '2.82.0' }
    Check 'Get-SourceVersion reads AssemblyFileVersion and skips a commented-out line' {
        (Get-SourceVersion "// [assembly: AssemblyFileVersion(""9.9.9.9"")]`r`n[assembly: AssemblyVersion(""2.82.0.0"")]`r`n[assembly: AssemblyFileVersion(""2.82.0.0"")]") -eq '2.82.0'
    }
    Check 'Assert-SameBuild names both versions on a mismatch' { Throws { Assert-SameBuild '2.82.0' '2.83.0' 'The Release app exe' } 'The Release app exe is version 2.83.0, but the footage shows 2.82.0' }
    Check 'Get-ExeMigrationNames reads the upgrades compiled into the real Release exe' {
        $src = Get-MigrationNames (Get-Content (Join-Path $repoRoot 'WindowsFormsApplication3\Infrastructure\DatabaseMigrator.cs') -Raw)
        $exe = Get-ExeMigrationNames (Join-Path $repoRoot 'WindowsFormsApplication3\bin\Release\net48\WindowsFormsApplication3.exe')
        ($src.Count -eq 7) -and (($exe -join ',') -eq ($src -join ','))
    }

    function New-FakeBuild([string]$root, [string]$logVersion, [string]$summaryVersion, [string]$sourceVersion, [bool]$extraUpgrade) {
        # A repo root and a demo run made of copies of the real build files; each argument can break one match.
        $repo = Join-Path $root 'repo'
        $app = Join-Path $repo 'WindowsFormsApplication3'
        foreach ($sub in 'bin\Release\net48', 'Properties', 'Infrastructure') { New-Item -ItemType Directory -Force -Path (Join-Path $app $sub) | Out-Null }
        Copy-Item (Join-Path $repoRoot 'WindowsFormsApplication3\bin\Release\net48\WindowsFormsApplication3.exe') (Join-Path $app 'bin\Release\net48\WindowsFormsApplication3.exe')
        $asm = Get-Content (Join-Path $repoRoot 'WindowsFormsApplication3\Properties\AssemblyInfo.cs') -Raw
        if ($sourceVersion) { $asm = [regex]::Replace($asm, 'AssemblyFileVersion\("[\d.]+"\)', ('AssemblyFileVersion("' + $sourceVersion + '.0")')) }
        Write-TextFile (Join-Path $app 'Properties\AssemblyInfo.cs') $asm
        $mig = Get-Content (Join-Path $repoRoot 'WindowsFormsApplication3\Infrastructure\DatabaseMigrator.cs') -Raw
        if ($extraUpgrade) { $mig += "`r`n                new Migration(""0099_AddFakeThing"", conn => { }),`r`n" }
        Write-TextFile (Join-Path $app 'Infrastructure\DatabaseMigrator.cs') $mig
        Copy-Item (Join-Path $repoRoot 'WindowsFormsApplication3\Form1.Layout.cs') (Join-Path $app 'Form1.Layout.cs')
        $vd = Join-Path $repo 'TestResults\validate-x'
        New-Item -ItemType Directory -Force -Path $vd | Out-Null
        $zip = if ($summaryVersion) { 'C:\x\artifacts\PizzaExpress-' + $summaryVersion + '-portable.zip' } else { 'C:\x\artifacts\package.zip' }
        Write-TextFile (Join-Path $vd 'summary.txt') (New-SummaryText $zip)
        $demo = Join-Path $root 'demo'
        New-Item -ItemType Directory -Force -Path $demo | Out-Null
        Write-TextFile (Join-Path $demo 'driver.log') ("INFO    main window found: 'Pizza Express New Zealand  " + $dash + "  v" + $logVersion + ".0' (pid 1)`r`nINFO    assertions so far: 105 PASS, 0 FAIL`r`n")
        return @{ Repo = $repo; Demo = $demo }
    }
    function Get-FactRow([string]$key) { return @($script:HiringFactRows | Where-Object { $_.Key -eq $key })[0] }
    $real = $null
    try { $real = Get-AppVersion $repoRoot } catch { }
    $fake = Join-Path ([System.IO.Path]::GetTempPath()) ('hiring-build-' + [guid]::NewGuid().ToString('N'))
    try {
        Check 'Get-HiringFacts passes when footage, Release exe, summary and source are one build (control)' {
            if (-not $real) { throw 'the Release app is not built; this check copies it' }
            $b = New-FakeBuild (Join-Path $fake 'same') $real $real '' $false
            $f = Get-HiringFacts $b.Repo $b.Demo
            (@($script:HiringFactRows | Where-Object { $_.Status -ne 'PASS' }).Count -eq 0) -and ($f['version'] -eq $real) -and ($script:HiringRecordedVersion -eq $real)
        }
        Check 'Get-HiringFacts refuses a Release exe of another version than the footage' {
            $b = New-FakeBuild (Join-Path $fake 'exe') '99.0.0' '99.0.0' '99.0.0' $false
            $null = Get-HiringFacts $b.Repo $b.Demo
            $v = Get-FactRow 'version'
            ($v.Status -eq 'FAIL') -and ($null -eq $v.Value) -and ($v.Note -like ('*The Release app exe is version ' + $real + ', but the footage shows 99.0.0*')) -and
                ((Get-FactRow 'tests').Status -eq 'PASS') -and ((Get-FactRow 'upgrades').Status -eq 'PASS')
        }
        Check 'Get-HiringFacts refuses a validation summary of another build (tests, coverage, gate)' {
            $b = New-FakeBuild (Join-Path $fake 'summary') $real '1.0.0' '' $false
            $null = Get-HiringFacts $b.Repo $b.Demo
            $bad = @('tests', 'coverage', 'gate' | Where-Object { (Get-FactRow $_).Status -eq 'FAIL' -and (Get-FactRow $_).Note -like ('*is version 1.0.0, but the footage shows ' + $real + '*') })
            ($bad.Count -eq 3) -and ((Get-FactRow 'version').Status -eq 'PASS') -and ((Get-FactRow 'checks').Status -eq 'PASS')
        }
        Check 'Get-HiringFacts refuses a validation summary that names no package version' {
            $b = New-FakeBuild (Join-Path $fake 'nopackage') $real '' '' $false
            $null = Get-HiringFacts $b.Repo $b.Demo
            ((Get-FactRow 'tests').Status -eq 'FAIL') -and ((Get-FactRow 'tests').Note -like '*does not say which version*')
        }
        Check 'Get-HiringFacts refuses source of another version (upgrades, minsize)' {
            $b = New-FakeBuild (Join-Path $fake 'source') $real $real '99.0.0' $false
            $null = Get-HiringFacts $b.Repo $b.Demo
            ((Get-FactRow 'upgrades').Status -eq 'FAIL') -and ((Get-FactRow 'minsize').Status -eq 'FAIL') -and
                ((Get-FactRow 'upgrades').Note -like ('*source (AssemblyInfo.cs) is version 99.0.0, but the footage shows ' + $real + '*')) -and ((Get-FactRow 'version').Status -eq 'PASS')
        }
        Check 'Get-HiringFacts refuses an upgrade that the Release exe does not hold' {
            $b = New-FakeBuild (Join-Path $fake 'upgrade') $real $real '' $true
            $null = Get-HiringFacts $b.Repo $b.Demo
            ((Get-FactRow 'upgrades').Status -eq 'FAIL') -and ((Get-FactRow 'upgrades').Note -like '*0099_AddFakeThing*') -and ((Get-FactRow 'minsize').Status -eq 'PASS')
        }
    }
    finally { if (Test-Path $fake) { Remove-Item $fake -Recurse -Force } }
    Write-Host ('self test: ' + $script:pass + ' PASS, ' + $script:fail + ' FAIL')
    return $script:fail
}

if ($SelfTest) {
    $f = Invoke-SelfTest $RepoRoot
    if ($f -gt 0) { exit 1 }
    exit 0
}

# ---------------------------------------------------------------- storyboard text

function Read-HiringTexts([string]$storyboardPath, $facts) {
    # Filled texts of the storyboard: cards (name -> ordered lines), narration (id, text), diagram texts, scene titles.
    $lines = Get-Content $storyboardPath
    $fill = {
        param([string]$t)
        foreach ($k in $facts.Keys) { $t = $t.Replace('{' + $k + '}', [string]$facts[$k]) }
        if ($t -match '\{[a-z_]+\}') { throw ('Unreplaced placeholder in storyboard text: ' + $t) }
        return $t
    }
    $look = @{}
    foreach ($r in (Get-TableRows $lines 'Look')) { $look[$r[0]] = $r[1] }
    $cards = @{}
    foreach ($r in (Get-TableRows $lines 'Cards')) {
        if (-not $cards.ContainsKey($r[0])) { $cards[$r[0]] = @{} }
        $cards[$r[0]][[int]$r[1]] = & $fill $r[2]
    }
    $cardLines = @{}
    foreach ($name in $cards.Keys) {
        $cardLines[$name] = @($cards[$name].Keys | Sort-Object | ForEach-Object { $cards[$name][$_] })
    }
    $narration = @()
    foreach ($r in (Get-TableRows $lines 'Narration')) { $narration += , @{ id = $r[0]; scene = [int]$r[1]; text = (& $fill $r[3]) } }
    $diagramTexts = @()
    foreach ($r in (Get-TableRows $lines 'Diagrams')) { if ($r[5]) { $diagramTexts += (& $fill $r[5]) } }
    $sceneTitles = @()
    foreach ($r in (Get-TableRows $lines 'Scenes')) { $sceneTitles += $r[1] }
    return @{ Look = $look; Cards = $cardLines; Narration = $narration; DiagramTexts = $diagramTexts; SceneTitles = $sceneTitles }
}

# ---------------------------------------------------------------- compose

function Invoke-HiringCompose([string]$runDir, [string]$ffmpeg, [string]$rawPath, $timeline, $segments, $texts, [bool]$silentOnly, [string]$silentName, [string]$voicedName) {
    $lines = @($timeline.lines | Sort-Object { [double]$_.start })
    $total = [double]$timeline.total
    $brand = '0x' + $texts.Look['brand'].TrimStart('#')
    $band = '0x' + $texts.Look['band'].TrimStart('#')
    $fontR = 'C\:/Windows/Fonts/segoeui.ttf'
    $fontB = 'C\:/Windows/Fonts/segoeuib.ttf'
    foreach ($f in 'segoeui.ttf', 'segoeuib.ttf') { if (-not (Test-Path (Join-Path $env:WINDIR ('Fonts\' + $f)))) { throw "Font $f (Segoe UI) not found." } }

    $composeDir = Join-Path $runDir 'compose'
    if (Test-Path $composeDir) { Remove-Item $composeDir -Recurse -Force }
    New-Item -ItemType Directory -Path $composeDir | Out-Null

    # Card filter chains (first line bold and large, the rest even).
    $preferred = @{ title = @(84, 56); work = @(84, 48, 48, 48, 48, 48); closing = @(96, 56) }
    $cardChain = @{}
    foreach ($name in $texts.Cards.Keys) {
        $t = [string[]]$texts.Cards[$name]
        $want = $preferred[$name]
        if ($null -eq $want) { throw "Card '$name' has no preferred sizes." }
        if ($want.Count -ne $t.Count) { throw "Card '$name' has $($t.Count) lines but $($want.Count) sizes." }
        $sizes = Get-CardSizes $t ([int[]]$want) $CardMaxWidth
        $cardChain[$name] = Get-CardFilters $name $t $sizes $composeDir $fontR $fontB
    }

    $measure = New-Measurer $CaptionFontSize
    $caps = Get-CaptionFilterParts $lines $measure $total $composeDir $fontR $CaptionFontSize $CaptionMaxWidth

    # One chain per segment; frame counts come from cumulative rounded boundaries so no drift builds up.
    $inputs = ''
    $inputCount = 0
    $graph = New-Object System.Text.StringBuilder
    $labels = ''
    $fit = Get-FitFilter $brand
    $segList = @($segments)
    for ($i = 0; $i -lt $segList.Count; $i++) {
        $s = $segList[$i]
        $f0 = [int][math]::Round([double]$s.start * 30)
        $f1 = [int][math]::Round([double]$s.end * 30)
        if ($i -eq $segList.Count - 1) { $f1 = [int][math]::Round($total * 30) }
        $n = $f1 - $f0
        if ($n -lt 1) { throw "Segment $i ($($s.kind) $($s.name)) is shorter than one frame." }
        $dur = Format-Num ($n / 30.0 + 0.5)
        $label = "[v$i]"
        $labels += $label
        if ($s.kind -eq 'card') {
            if (-not $cardChain.ContainsKey([string]$s.name)) { throw "Segment $i shows card '$($s.name)', which is not in the storyboard." }
            [void]$graph.Append('color=c=' + $brand + ':s=1920x1080:r=30:d=' + $dur + ',trim=end_frame=' + $n + ',format=rgb24,setsar=1,' + $cardChain[[string]$s.name] + $label + ";`n")
        }
        elseif ($s.kind -eq 'diagram') {
            if (-not (Test-Path ([string]$s.png))) { throw "Diagram image missing: $($s.png)" }
            $inputs += ' -loop 1 -framerate 30 -t ' + $dur + ' -i ' + (Quote-Arg ([string]$s.png))
            [void]$graph.Append('[' + $inputCount + ':v]fps=30,trim=end_frame=' + $n + ',setpts=PTS-STARTPTS,' + $fit + $label + ";`n")
            $inputCount++
        }
        elseif ($s.kind -eq 'clip') {
            $inputs += ' -ss ' + (Format-Num ([double]$s.srcStart)) + ' -t ' + (Format-Num ([double]$s.play)) + ' -i ' + (Quote-Arg $rawPath)
            [void]$graph.Append('[' + $inputCount + ':v]setpts=PTS-STARTPTS,fps=30,' + $fit + ',tpad=stop_mode=clone:stop_duration=' + (Format-Num ([double]$s.hold + 2)) +
                ',trim=end_frame=' + $n + ',setpts=PTS-STARTPTS' + $label + ";`n")
            $inputCount++
        }
        else { throw "Segment $i has unknown kind '$($s.kind)'." }
    }
    $capParts = Split-CaptionLines $caps.Parts $composeDir
    [void]$graph.Append($labels + 'concat=n=' + $segList.Count + ':v=1:a=0,drawbox=x=0:y=960:w=1920:h=120:color=' + $band + ':t=fill,' + ($capParts -join ',') +
        ',scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p[vout]')
    Write-TextFile (Join-Path $composeDir 'video.fgs') $graph.ToString()

    $silentPath = Join-Path $runDir $silentName
    Write-Step ('compose: video (silent) ' + $silentName + ' from ' + $segList.Count + ' segments')
    $log = Join-Path $runDir 'ffmpeg-video.log'
    $args1 = '-y -hide_banner -nostats' + $inputs + ' -/filter_complex compose/video.fgs -map "[vout]" -an ' +
        '-c:v libx264 -preset medium -crf 20 -pix_fmt yuv420p -r 30 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv ' +
        '-movflags +faststart ' + (Quote-Arg $silentName)
    $code = Invoke-Native $ffmpeg $args1 $log $runDir
    if ($code -ne 0 -or -not (Test-Path $silentPath)) { Show-LogTail $log 12; throw "ffmpeg video encode failed (exit $code); see $log" }

    if (-not $silentOnly) {
        Write-Step ('compose: narration ' + $voicedName)
        $null = Invoke-NarrationMix $runDir $composeDir $ffmpeg $lines $total $silentName $voicedName
    }
    return @{ SilentPath = $silentPath; Srt = $caps.Srt; Lines = $lines; Total = $total }
}

function Write-ContactSheets([string]$runDir, [string]$ffmpeg, [string]$silentName, $segments, $lines) {
    # Two 4x4 sheets (first half and second half of the segments), each frame 1 s into its segment.
    $segList = @($segments)
    $half = [int][math]::Ceiling($segList.Count / 2.0)
    $groups = @(, @($segList[0..($half - 1)]))
    $groups += , @($segList[$half..($segList.Count - 1)])
    $names = @('contact-sheet.png', 'contact-sheet-2.png')
    for ($g = 0; $g -lt 2; $g++) {
        $grp = @($groups[$g])
        $pick = @()
        $pick = Select-SheetSegments $grp $lines 16
        $times = @()
        foreach ($s in $pick) {
            $len = [double]$s.end - [double]$s.start
            $t = [double]$s.start + [math]::Min(1.0, $len / 2.0)
            $times += ([math]::Round($t * 30) / 30.0)
        }
        $sel = ($times | ForEach-Object { 'lt(abs(t-' + (Format-Num $_) + '),0.0167)' }) -join '+'
        $fgs = 'sheet' + ($g + 1) + '.fgs'
        Write-TextFile (Join-Path $runDir ('compose\' + $fgs)) ("[0:v]select='" + $sel + "',scale=480:270,tile=4x4[sheet]")
        $log = Join-Path $runDir ('ffmpeg-sheet' + ($g + 1) + '.log')
        $args3 = '-y -hide_banner -nostats -i ' + (Quote-Arg $silentName) + ' -/filter_complex compose/' + $fgs + ' -map "[sheet]" -frames:v 1 -fps_mode passthrough ' + $names[$g]
        $code = Invoke-Native $ffmpeg $args3 $log $runDir
        if ($code -ne 0 -or -not (Test-Path (Join-Path $runDir $names[$g]))) { Show-LogTail $log 12; throw "contact sheet $($g + 1) failed (exit $code); see $log" }
    }
}

function Write-TextDeliverables([string]$runDir, $timeline, $compose, [string]$version) {
    Write-TextFile (Join-Path $runDir ($BaseName + '.srt')) $compose.Srt.ToString()

    # Get-ChapterList expects the demo's numbering (closing scene 10 ends the video): add a marker scene at the end.
    $scenes = @($timeline.scenes | Sort-Object scene)
    $marker = New-Object psobject -Property @{ scene = 10; title = 'end'; target = 0; start = $compose.Total; end = $compose.Total; done = $true }
    $adapted = New-Object psobject -Property @{ scenes = @($scenes + $marker) }
    $chapters = Get-ChapterList $adapted
    $chText = ($chapters | ForEach-Object { (Format-Clock $_.Start) + ' ' + $_.Title }) -join "`r`n"
    Write-TextFile (Join-Path $runDir 'chapters.txt') ($chText + "`r`n")

    $md = New-Object System.Text.StringBuilder
    [void]$md.Append("# Pizza Express NZ POS - How I built it - narration script`r`n`r`n")
    [void]$md.Append('Version shown: ' + $version + '. Voice: ' + [string]$timeline.voice + '. Video length ' + (Format-Clock $compose.Total) + ". Times are video time (m:ss).`r`n")
    foreach ($s in $scenes) {
        [void]$md.Append("`r`n## Scene " + $s.scene + ' - ' + $s.title + ' (' + (Format-Clock ([double]$s.start)) + '-' + (Format-Clock ([double]$s.end)) + ")`r`n`r`n")
        foreach ($ln in ($compose.Lines | Where-Object { $_.scene -eq $s.scene })) {
            [void]$md.Append('- [' + (Format-Clock ([double]$ln.start)) + '] ' + $ln.id + ': ' + $ln.text + "`r`n")
        }
    }
    Write-TextFile (Join-Path $runDir 'narration-script.md') $md.ToString()
    return $chapters
}

# ---------------------------------------------------------------- verdict

function Get-ProbeText([string]$ffprobe, [string]$runDir, [string]$file) {
    $log = Join-Path $runDir ('ffprobe-' + [System.IO.Path]::GetFileNameWithoutExtension($file) + '.txt')
    $code = Invoke-Native $ffprobe ('-v error -show_entries stream=index,codec_type,codec_name,width,height,r_frame_rate,pix_fmt,sample_rate,channels:format=duration -of default=nw=1 ' + (Quote-Arg $file)) $log $runDir
    if ($code -ne 0) { throw "ffprobe failed on $file (exit $code)" }
    return (Get-Content $log -Raw)
}

function Get-HiringVerdict([string]$runDir, [string]$ffprobe, [string]$ffmpeg, $timeline, $compose, [string]$silentName, [string]$voicedName, [bool]$silentOnly) {
    $reasons = @()
    foreach ($s in @($timeline.scenes | Sort-Object scene)) {
        $actual = [double]$s.end - [double]$s.start
        $ratio = $actual / [double]$s.target
        if ($ratio -lt $SceneRatioMin -or $ratio -gt $SceneRatioMax) {
            $reasons += ('scene ' + $s.scene + ' (' + $s.title + ') takes ' + (Format-Num $actual) + ' s, ' + (Format-Num $ratio) + 'x its target of ' + (Format-Num ([double]$s.target)) + ' s (allowed 0.70-1.30x)')
        }
    }
    $air = Get-LongestGap $compose.Lines $compose.Total
    if ($air -gt $DeadAirLimit) { $reasons += ('longest gap without narration ' + (Format-Num $air) + ' s is above ' + (Format-Num $DeadAirLimit) + ' s') }

    $probe = Get-ProbeText $ffprobe $runDir $compose.SilentPath
    $durMatch = [regex]::Match($probe, 'duration=([\d.]+)')
    if (-not $durMatch.Success) { throw "No duration in ffprobe output of $silentName" }
    $duration = [double]::Parse($durMatch.Groups[1].Value, $inv)
    if ($duration -lt $GoodMinSeconds -or $duration -gt $GoodMaxSeconds) {
        $reasons += ('final duration ' + (Format-Clock $duration) + ' (' + (Format-Num $duration) + ' s) is outside 5:00-7:00')
    }
    if ($probe -notmatch 'width=1920' -or $probe -notmatch 'height=1080' -or $probe -notmatch 'r_frame_rate=30/1' -or $probe -notmatch 'codec_name=h264' -or $probe -notmatch 'pix_fmt=yuv420p') {
        $reasons += 'silent mp4 is not 1920x1080 30/1 h264 yuv420p'
    }
    if ($probe -match 'codec_type=audio') { $reasons += 'silent mp4 has an audio stream' }
    if (-not $silentOnly) {
        $vprobe = Get-ProbeText $ffprobe $runDir (Join-Path $runDir $voicedName)
        if ($vprobe -notmatch 'codec_name=aac') { $reasons += 'narrated mp4 has no AAC audio' }
        $vlog = Join-Path $runDir 'ffmpeg-volume.log'
        $null = Invoke-Native $ffmpeg ('-hide_banner -nostats -i ' + (Quote-Arg $voicedName) + ' -af volumedetect -vn -f null -') $vlog $runDir
        $vm = [regex]::Match((Get-Content $vlog -Raw), 'max_volume: (-?[\d.]+) dB')
        if (-not $vm.Success) { $reasons += 'volumedetect found no audio level' }
        else {
            $maxVol = [double]::Parse($vm.Groups[1].Value, $inv)
            Write-Host ('  narration max volume ' + (Format-Num $maxVol) + ' dB')
            if ($maxVol -lt -20) { $reasons += ('narration is too quiet (max volume ' + (Format-Num $maxVol) + ' dB)') }
        }
    }

    # SRT must equal the computed timeline: same number of cues, same start times.
    $srtText = Get-Content (Join-Path $runDir ($BaseName + '.srt')) -Raw
    $cues = [regex]::Matches($srtText, '(?m)^(\d+)\r?\n(\d\d:\d\d:\d\d,\d\d\d) --> ')
    if ($cues.Count -ne $compose.Lines.Count) { $reasons += ('SRT has ' + $cues.Count + ' cues for ' + $compose.Lines.Count + ' narration lines') }
    else {
        for ($i = 0; $i -lt $cues.Count; $i++) {
            if ($cues[$i].Groups[2].Value -ne (Format-Srt ([double]$compose.Lines[$i].start))) { $reasons += ('SRT cue ' + ($i + 1) + ' does not start at the timeline time of ' + $compose.Lines[$i].id); break }
        }
    }

    $estimated = if ($silentOnly) { ', estimated line lengths, no voice' } else { '' }
    if ($reasons.Count -eq 0) { $line = 'HIRING VIDEO GOOD (final duration ' + (Format-Clock $duration) + ', ' + (Format-Num $duration) + ' s' + $estimated + ')' }
    else { $line = 'HIRING VIDEO NOT GOOD: ' + ($reasons -join '; ') }
    Write-TextFile (Join-Path $runDir 'verdict.txt') ($line + "`r`n")
    return @{ Good = ($reasons.Count -eq 0); Line = $line }
}

function Stop-NotGood([string]$outDir, $reasons) {
    $line = 'HIRING VIDEO NOT GOOD: ' + ($reasons -join '; ')
    if (Test-Path $outDir) { Write-TextFile (Join-Path $outDir 'verdict.txt') ($line + "`r`n") }
    Write-Host ''
    Write-Host $line
    exit 1
}

# ---------------------------------------------------------------- main

try {
    Set-Location $RepoRoot
    Initialize-Toolchain

    $demoRunDir = if ([System.IO.Path]::IsPathRooted($DemoRun)) { $DemoRun } else { Join-Path $RepoRoot $DemoRun }
    $demoRunDir = (Resolve-Path $demoRunDir).Path
    $rawPath = Join-Path $demoRunDir 'raw.mkv'
    $demoTimeline = Join-Path $demoRunDir 'timeline.json'
    foreach ($p in $rawPath, $demoTimeline, (Join-Path $demoRunDir 'driver.log')) { if (-not (Test-Path $p)) { throw "Demo run is missing $p" } }

    $stamp = Get-Date -Format 'yyyyMMdd-HHmm'
    if ([string]::IsNullOrWhiteSpace($OutDir)) { $runDir = Join-Path $RepoRoot ('artifacts\demo\' + $stamp + '-hiring') }
    elseif ([System.IO.Path]::IsPathRooted($OutDir)) { $runDir = $OutDir }
    else { $runDir = Join-Path $RepoRoot $OutDir }
    $runDir = [System.IO.Path]::GetFullPath($runDir)
    if (-not (Test-OutDirSafe $runDir $demoRunDir)) { throw "Refusing output folder ${runDir}: it is the demo run folder, inside it or above it ($demoRunDir). The demo footage is read-only." }

    $ffmpeg = Find-Ffmpeg $FfmpegPath
    $ffprobe = Find-Ffprobe $ffmpeg
    if (Test-Path $runDir) { if (@(Get-ChildItem $runDir -Force).Count -gt 0) { throw "Output folder is not empty: $runDir" } }
    else { New-Item -ItemType Directory -Path $runDir | Out-Null }
    Write-Step ('hiring video -> ' + $runDir)

    Write-Step 'build DemoDriver'
    $dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
    $log = Join-Path $runDir 'build-driver.log'
    $code = Invoke-Native $dotnet ('build ' + (Quote-Arg (Join-Path $RepoRoot 'tools\DemoDriver\DemoDriver.csproj')) + ' --configuration Release -v minimal') $log $RepoRoot
    if ($code -ne 0) { Show-LogTail $log 12; throw "DemoDriver build failed (exit $code); see $log" }
    $driver = Join-Path $RepoRoot 'tools\DemoDriver\bin\Release\net48\DemoDriver.exe'
    if (-not (Test-Path $driver)) { throw "DemoDriver.exe not found: $driver" }

    # Facts: refuse to build when any of the seven cannot be measured.
    Write-Step 'measure facts'
    $facts = Get-HiringFacts $RepoRoot $demoRunDir
    $factRows = $script:HiringFactRows
    Write-TextFile (Join-Path $runDir 'facts-check.txt') (Format-FactsCheck $factRows $script:HiringRecordedVersion)
    Write-Host ('  recorded build ' + $script:HiringRecordedVersion)
    foreach ($r in $factRows) { Write-Host ('  ' + $r.Status + ' ' + $r.Key + ' = ' + $r.Value) }
    $badFacts = @($factRows | Where-Object { $_.Status -ne 'PASS' })
    if ($badFacts.Count -gt 0) { Stop-NotGood $runDir @($badFacts | ForEach-Object { 'fact ' + $_.Key + ' FAIL: ' + $_.Note }) }
    $json = '{' + ((($FactKeys | ForEach-Object { '"' + $_ + '": "' + $facts[$_] + '"' })) -join ', ') + '}'
    Write-TextFile (Join-Path $runDir 'facts.json') $json

    # Text checks on the filled storyboard, before any audio is rendered.
    Write-Step 'check texts'
    $storyboard = Join-Path $RepoRoot 'docs\demo\hiring-storyboard.md'
    $texts = Read-HiringTexts $storyboard $facts
    $everyText = @($texts.Narration | ForEach-Object { $_.text }) + @($texts.Cards.Values | ForEach-Object { $_ }) + @($texts.DiagramTexts) + @($texts.SceneTitles)
    $pre = @()
    foreach ($h in @(Test-BannedText ([string[]]$everyText))) { $pre += ('banned text: ' + $h) }
    $measure = New-Measurer $CaptionFontSize
    foreach ($h in @(Test-CaptionsFit $texts.Narration $measure $CaptionMaxWidth)) { $pre += ('caption does not fit in 2 lines: ' + $h) }
    if ($pre.Count -gt 0) { Stop-NotGood $runDir $pre }
    Write-Host ('  ' + $everyText.Count + ' texts clean, ' + $texts.Narration.Count + ' captions fit')

    Write-Step 'DemoDriver --mode hiring'
    $drvArgs = '--mode hiring --storyboard ' + (Quote-Arg $storyboard) + ' --facts ' + (Quote-Arg (Join-Path $runDir 'facts.json')) +
        ' --demo-timeline ' + (Quote-Arg $demoTimeline) + ' --out ' + (Quote-Arg $runDir) + ' --rate ' + $VoiceRate
    if ($NoVoice) { $drvArgs += ' --no-voice' } else { $drvArgs += ' --voice ' + (Quote-Arg $Voice) }
    $log = Join-Path $runDir 'driver-console.log'
    $code = Invoke-Native $driver $drvArgs $log $runDir
    if ($code -ne 0) { Show-LogTail $log 12; Show-LogTail (Join-Path $runDir 'driver.log') 12; throw "DemoDriver --mode hiring exited with code $code; see $log" }

    $timeline = Get-Content (Join-Path $runDir 'timeline.json') -Raw | ConvertFrom-Json
    $segParsed = Get-Content (Join-Path $runDir 'segments.json') -Raw | ConvertFrom-Json
    $segments = @($segParsed)
    $drvLines = @($timeline.lines | Sort-Object { [double]$_.start })
    if ($drvLines.Count -ne $texts.Narration.Count) { throw ('Driver timeline has ' + $drvLines.Count + ' lines, the storyboard text check saw ' + $texts.Narration.Count) }
    for ($i = 0; $i -lt $drvLines.Count; $i++) {
        if ($drvLines[$i].id -ne $texts.Narration[$i].id -or $drvLines[$i].text -ne $texts.Narration[$i].text) { throw ('Driver timeline line ' + $drvLines[$i].id + ' differs from the checked storyboard text.') }
    }
    Write-Host ('  plan: ' + $drvLines.Count + ' lines, ' + $segments.Count + ' segments, total ' + (Format-Num ([double]$timeline.total)) + ' s')

    $silentName = $BaseName + '-silent.mp4'
    $voicedName = $BaseName + '.mp4'
    $compose = Invoke-HiringCompose $runDir $ffmpeg $rawPath $timeline $segments $texts ([bool]$NoVoice) $silentName $voicedName

    Write-Step 'compose: contact sheets, SRT, chapters, script'
    Write-ContactSheets $runDir $ffmpeg $silentName $segments $compose.Lines
    $chapters = Write-TextDeliverables $runDir $timeline $compose $facts['version']
    Write-Host ('  chapters: ' + (($chapters | ForEach-Object { (Format-Clock $_.Start) + ' ' + $_.Title }) -join ' | '))

    Write-Step 'checks'
    $verdict = Get-HiringVerdict $runDir $ffprobe $ffmpeg $timeline $compose $silentName $voicedName ([bool]$NoVoice)
    Write-Host ''
    Write-Host ('Run folder: ' + $runDir)
    Write-Host $verdict.Line
    if (-not $verdict.Good) { exit 1 }
    exit 0
}
catch {
    Write-Host ''
    Write-Host ('ERROR: ' + $_.Exception.Message)
    exit 2
}
