<#
.SYNOPSIS
  One command for the narrated demo video: build, record with DemoDriver, compose.

.DESCRIPTION
  Full run (takes over the mouse and keyboard for about 9 minutes - hands off):
    1. builds the Release solution and DemoDriver (logs in the run folder)
    2. reads the app version (FileVersion of the Release exe, 2.82.0 form)
    3. real-database guard before (%APPDATA%\PizzaExpress\orders.db)
    4. DemoDriver --mode all --record raw.mkv into artifacts\demo\<yyyyMMdd-HHmm>\
    5. real-database guard after: aborts loudly if the real database changed
    6. composes the video (same code as -ComposeOnly)

  Compose reads timeline.json (scene and narration times, seconds since the capture started) and
  builds one 1920x1080 30 fps H.264 video whose clock is the timeline clock: title card up to scene 1,
  the captured footage, the trust card and the closing card (their lengths come from the timeline),
  with captions burned into a 120 px band and the narration WAV files placed at their timestamps.
  Footage is never sped up or slowed down.

  Deliverables in the run folder:
    PizzaExpress-v<version>-demo-Arsh.mp4          captions and narration
    PizzaExpress-v<version>-demo-Arsh-silent.mp4   captions only, no audio stream
    PizzaExpress-v<version>-demo-Arsh.srt, chapters.txt, narration-script.md, contact-sheet.png
    verdict.txt, driver.log, timeline.json, ffmpeg-*.log, compose\ (work files)

  The trust card needs measured numbers: {tests}, {coverage} and {gate} come from the newest
  TestResults\validate-*\summary.txt, and compose refuses to build the card unless every step there is PASS.

  Compose always writes the deliverables, then prints RUN GOOD or RUN NOT GOOD: <reasons> and exits 1
  when not good. Not good = a scene outside +-30% of its storyboard target, longest dead air above
  2.5 s, final duration outside 5:00-7:45, an assertion FAIL in driver.log, an aborted run, or the real-DB
  guard reporting a change (or not reporting at all).

.PARAMETER DryRun
  Driver only: fast pacing, no capture, no compose (artifacts\demo\dryrun-<stamp>).
.PARAMETER NoVoice
  No text-to-speech; silent outputs only (no narrated mp4, no audio stream). Captions still come from the timeline.
.PARAMETER Voice
  Windows voice name for the narration (default: the driver's default, Zira).
.PARAMETER ComposeOnly
  Re-compose from an existing run folder (raw.mkv + timeline.json + narration). Writes the deliverables into
  that folder and never modifies raw.mkv, timeline.json, driver.log or narration\.
.PARAMETER FfmpegPath
  ffmpeg.exe; otherwise PATH, the WinGet Links folder, then the WinGet Gyan.FFmpeg package folder.

.EXAMPLE
  .\scripts\Record-Demo.ps1
  .\scripts\Record-Demo.ps1 -ComposeOnly .\artifacts\demo\20261209-1200
#>
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path,
    [switch]$DryRun,
    [switch]$NoVoice,
    [string]$Voice = '',
    [string]$ComposeOnly = '',
    [string]$FfmpegPath = ''
)

$ErrorActionPreference = 'Stop'

$GoodMinSeconds = 300.0        # 5:00
$GoodMaxSeconds = 465.0        # 7:45
$SceneRatioMin = 0.70
$SceneRatioMax = 1.30
$DeadAirLimit = 2.5
$CaptionFontSize = 40
$CaptionMaxWidth = 1760

# Shared helpers (also used by Make-HiringVideo.ps1); defines $inv and $MinChapterSeconds.
. (Join-Path $PSScriptRoot 'DemoVideo.Common.ps1')

# ---------------------------------------------------------------- helpers

function Invoke-DriverWithGuard([string]$file, [string[]]$arguments) {
    # Real-database guard around the driver: snapshot before, run, and the after-check always runs (finally),
    # whatever the driver does. A change aborts with exit 3 and a loud banner. Returns the driver exit code.
    $before = Get-RealDbSnapshot
    Write-Host ('  real DB before: ' + $before)
    $driverExit = -1
    try {
        $driverExit = Invoke-NativeLive $file $arguments
    }
    finally {
        $after = Get-RealDbSnapshot
        Write-Host ('  real DB after:  ' + $after)
        if ($after -ne $before) {
            Write-Host ''
            Write-Host '#############################################################'
            Write-Host '# ABORT: THE REAL SHOP DATABASE CHANGED DURING THE DEMO RUN #'
            Write-Host '#############################################################'
            Write-Host ('before: ' + $before)
            Write-Host ('after:  ' + $after)
            Write-Host 'Nothing was composed. Check the PizzaExpress folder under %APPDATA% before anything else.'
            exit 3
        }
    }
    return $driverExit
}

function Get-RealDbSnapshot {
    $path = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'PizzaExpress\orders.db'
    if (-not (Test-Path $path)) { return ($path + ' | missing') }
    $fi = Get-Item $path
    return ($path + ' | ' + $fi.Length + ' bytes | last-write ticks ' + $fi.LastWriteTimeUtc.Ticks)
}

function Read-Storyboard([string]$path) {
    $lines = Get-Content $path
    $look = @{}
    foreach ($r in (Get-TableRows $lines 'Look')) { $look[$r[0]] = $r[1] }
    foreach ($k in 'brand', 'band', 'font') { if (-not $look.ContainsKey($k)) { throw "Storyboard Look table lacks '$k'." } }
    $cards = @{}
    foreach ($r in (Get-TableRows $lines 'Cards')) {
        if (-not $cards.ContainsKey($r[0])) { $cards[$r[0]] = @{} }
        $cards[$r[0]][[int]$r[1]] = $r[2]
    }
    foreach ($k in 'title', 'trust', 'closing') { if (-not $cards.ContainsKey($k)) { throw "Storyboard Cards table lacks '$k'." } }
    return @{ Look = $look; Cards = $cards }
}

# ---------------------------------------------------------------- compose

function Invoke-Compose([string]$runDir, [string]$repoRoot, [string]$ffmpeg, [string]$ffprobe, [bool]$silentOnly, [string]$version) {
    $timelinePath = Join-Path $runDir 'timeline.json'
    if (-not (Test-Path $timelinePath)) { throw "timeline.json not found in $runDir" }
    $timeline = Get-Content $timelinePath -Raw | ConvertFrom-Json
    if (-not $timeline.recorded -or [string]::IsNullOrEmpty([string]$timeline.rawVideo)) { throw 'timeline.json has no recorded capture (recorded=false); nothing to compose.' }
    $rawPath = Join-Path $runDir ([string]$timeline.rawVideo)
    if (-not (Test-Path $rawPath)) { throw "Raw capture not found: $rawPath" }
    $scenes = @($timeline.scenes | Sort-Object scene)
    $lines = @($timeline.lines | Sort-Object start)
    if ($scenes.Count -ne 11) { throw "timeline.json should have 11 scenes, found $($scenes.Count)." }
    if ($lines.Count -eq 0) { throw 'timeline.json has no narration lines.' }

    $sc = @{}
    foreach ($s in $scenes) { $sc[[int]$s.scene] = $s }
    $s1Start = [double]$sc[1].start
    $s10Start = [double]$sc[10].start
    $total = [double]$sc[10].end
    $captureEnd = if ($null -ne $timeline.captureEnd) { [double]$timeline.captureEnd } else { [double]$sc[9].start }
    if (-not ($s1Start -gt 0 -and $captureEnd -gt $s1Start -and $s10Start -ge $captureEnd -and $total -gt $s10Start)) {
        throw "Inconsistent timeline times (scene 1 start $s1Start, capture end $captureEnd, scene 10 start $s10Start, end $total)."
    }

    $story = Read-Storyboard (Join-Path $repoRoot 'docs\demo\storyboard.md')
    $brand = '0x' + $story.Look['brand'].TrimStart('#')
    $band = '0x' + $story.Look['band'].TrimStart('#')
    $stats = Read-ValidationSummary $repoRoot
    Write-Host ("  trust numbers: " + $stats.Tests + " tests, " + $stats.Coverage + "% coverage, gate " + $stats.Gate + "% (" + $stats.Source + ")")

    $fontR = 'C\:/Windows/Fonts/segoeui.ttf'
    $fontB = 'C\:/Windows/Fonts/segoeuib.ttf'
    foreach ($f in 'segoeui.ttf', 'segoeuib.ttf') { if (-not (Test-Path (Join-Path $env:WINDIR ('Fonts\' + $f)))) { throw "Font $f (Segoe UI) not found." } }

    $composeDir = Join-Path $runDir 'compose'
    if (Test-Path $composeDir) { Remove-Item $composeDir -Recurse -Force }
    New-Item -ItemType Directory -Path $composeDir | Out-Null

    # Cards
    $cardText = @{}
    foreach ($name in 'title', 'trust', 'closing') {
        $arr = @()
        foreach ($k in ($story.Cards[$name].Keys | Sort-Object)) {
            $t = $story.Cards[$name][$k]
            $t = $t.Replace('{version}', $version).Replace('{tests}', $stats.Tests).Replace('{coverage}', $stats.Coverage).Replace('{gate}', $stats.Gate)
            if ($t -match '\{[a-z]+\}') { throw "Card '$name' line $k has an unreplaced placeholder: $t" }
            $arr += $t
        }
        $cardText[$name] = $arr
    }
    $titleChain = Get-CardFilters 'title' $cardText['title'] @(100, 56, 48, 40) $composeDir $fontR $fontB
    $trustChain = Get-CardFilters 'trust' $cardText['trust'] @(84, 48, 48, 48, 48, 48, 48) $composeDir $fontR $fontB
    $closingChain = Get-CardFilters 'closing' $cardText['closing'] @(96, 56) $composeDir $fontR $fontB

    # Captions: window = line start .. audio end (+0.25 s), never overlapping the next line.
    $measure = New-Measurer $CaptionFontSize
    $caps = Get-CaptionFilterParts $lines $measure $total $composeDir $fontR $CaptionFontSize $CaptionMaxWidth
    $capParts = $caps.Parts
    $srt = $caps.Srt

    # Video filtergraph. Everything is drawn in RGB; one final conversion to BT.709 yuv420p.
    $d0 = $s1Start
    $d2 = $s10Start - $captureEnd
    $d3 = $total - $s10Start
    $bg = 'color=c=' + $brand + ':s=1920x1080:r=30:d='
    $graph = New-Object System.Text.StringBuilder
    [void]$graph.Append($bg + (Format-Num $d0) + ',format=rgb24,setsar=1,' + $titleChain + "[v0];`n")
    [void]$graph.Append('[0:v]trim=start=' + (Format-Num $s1Start) + ':end=' + (Format-Num $captureEnd) + ',setpts=PTS-STARTPTS,fps=30,' +
        (Get-FitFilter $brand) + "[v1];`n")
    [void]$graph.Append($bg + (Format-Num $d2) + ',format=rgb24,setsar=1,' + $trustChain + "[v2];`n")
    [void]$graph.Append($bg + (Format-Num $d3) + ',format=rgb24,setsar=1,' + $closingChain + "[v3];`n")
    [void]$graph.Append('[v0][v1][v2][v3]concat=n=4:v=1:a=0,drawbox=x=0:y=960:w=1920:h=120:color=' + $band + ':t=fill,' + ($capParts -join ',') +
        ',scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p[vout]')
    Write-TextFile (Join-Path $composeDir 'video.fgs') $graph.ToString()

    $silentName = 'PizzaExpress-v' + $version + '-demo-Arsh-silent.mp4'
    $voicedName = 'PizzaExpress-v' + $version + '-demo-Arsh.mp4'
    $silentPath = Join-Path $runDir $silentName
    Write-Step ('compose: video (silent) ' + $silentName)
    $log = Join-Path $runDir 'ffmpeg-video.log'
    $args1 = '-y -hide_banner -nostats -i ' + (Quote-Arg ([string]$timeline.rawVideo)) + ' -/filter_complex compose/video.fgs -map "[vout]" -an ' +
        '-c:v libx264 -preset medium -crf 20 -pix_fmt yuv420p -r 30 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv ' +
        '-movflags +faststart ' + (Quote-Arg $silentName)
    $code = Invoke-Native $ffmpeg $args1 $log $runDir
    if ($code -ne 0 -or -not (Test-Path $silentPath)) { Show-LogTail $log 12; throw "ffmpeg video encode failed (exit $code); see $log" }

    # Narration: place every WAV at its timestamp, mix without the 1/N level drop, mux onto the finished video.
    if (-not $silentOnly) {
        Write-Step ('compose: narration ' + $voicedName)
        $null = Invoke-NarrationMix $runDir $composeDir $ffmpeg $lines $total $silentName $voicedName
    }

    # Contact sheet: 16 frames (title, footage spread, trust card, closing card).
    Write-Step 'compose: contact sheet'
    $times = @(($d0 / 2))
    $footLen = $captureEnd - $s1Start
    for ($i = 0; $i -lt 13; $i++) { $times += ($s1Start + $footLen * (($i + 0.5) / 13.0)) }
    $times += ($captureEnd + $d2 / 2)
    $times += ($s10Start + $d3 / 2)
    $sel = ($times | ForEach-Object { 'lt(abs(t-' + (Format-Num $_) + '),0.0167)' }) -join '+'
    Write-TextFile (Join-Path $composeDir 'sheet.fgs') ("[0:v]select='" + $sel + "',scale=480:270,tile=4x4[sheet]")
    $log = Join-Path $runDir 'ffmpeg-sheet.log'
    $args3 = '-y -hide_banner -nostats -i ' + (Quote-Arg $silentName) + ' -/filter_complex compose/sheet.fgs -map "[sheet]" -frames:v 1 -fps_mode passthrough contact-sheet.png'
    $code = Invoke-Native $ffmpeg $args3 $log $runDir
    if ($code -ne 0 -or -not (Test-Path (Join-Path $runDir 'contact-sheet.png'))) { Show-LogTail $log 12; throw "contact sheet failed (exit $code); see $log" }

    # Text deliverables
    $base = 'PizzaExpress-v' + $version + '-demo-Arsh'
    Write-TextFile (Join-Path $runDir ($base + '.srt')) $srt.ToString()
    $chapters = Get-ChapterList $timeline
    $chText = ($chapters | ForEach-Object { (Format-Clock $_.Start) + ' ' + $_.Title }) -join "`r`n"
    Write-TextFile (Join-Path $runDir 'chapters.txt') ($chText + "`r`n")

    $md = New-Object System.Text.StringBuilder
    [void]$md.Append("# Pizza Express NZ POS v$version - demo narration script`r`n`r`n")
    [void]$md.Append('Voice: ' + [string]$timeline.voice + '. Video length ' + (Format-Clock $total) + ". Times are video time (m:ss).`r`n")
    foreach ($s in $scenes) {
        [void]$md.Append("`r`n## Scene " + $s.scene + ' - ' + $s.title + ' (' + (Format-Clock ([double]$s.start)) + '-' + (Format-Clock ([double]$s.end)) + ")`r`n`r`n")
        foreach ($ln in ($lines | Where-Object { $_.scene -eq $s.scene })) {
            [void]$md.Append('- [' + (Format-Clock ([double]$ln.start)) + '] ' + $ln.id + ': ' + $ln.text + "`r`n")
        }
    }
    Write-TextFile (Join-Path $runDir 'narration-script.md') $md.ToString()

    return @{ Timeline = $timeline; Scenes = $scenes; SilentPath = $silentPath; Total = $total }
}

function Get-Verdict([string]$runDir, [string]$ffprobe, $compose) {
    $reasons = @()
    $timeline = $compose.Timeline
    if ($timeline.aborted) { $reasons += 'the run was aborted (timeline aborted=true)' }

    foreach ($s in $compose.Scenes) {
        $actual = [double]$s.end - [double]$s.start
        $ratio = $actual / [double]$s.target
        if ($ratio -lt $SceneRatioMin -or $ratio -gt $SceneRatioMax) {
            $reasons += ('scene ' + $s.scene + ' (' + $s.title + ') took ' + (Format-Num $actual) + ' s, ' + (Format-Num $ratio) + 'x its target of ' + (Format-Num ([double]$s.target)) + ' s (allowed 0.70-1.30x)')
        }
    }

    $logPath = Join-Path $runDir 'driver.log'
    if (-not (Test-Path $logPath)) {
        $reasons += 'driver.log is missing (dead air, assertions and the real-DB guard cannot be checked)'
    }
    else {
        $log = Get-Content $logPath
        $dead = @($log | Where-Object { $_ -match 'longest dead air ([\d.]+) s' })
        if ($dead.Count -eq 0) { $reasons += 'driver.log has no dead-air figure' }
        else {
            [void]($dead[-1] -match 'longest dead air ([\d.]+) s')
            $air = [double]::Parse($Matches[1], $inv)
            if ($air -gt $DeadAirLimit) { $reasons += ('longest dead air ' + (Format-Num $air) + ' s is above ' + (Format-Num $DeadAirLimit) + ' s') }
        }
        $failLines = @($log | Where-Object { $_ -match '^\S+\s+\+\s+\S+\s+FAIL\s' })
        $sumLines = @($log | Where-Object { $_ -match 'assertions so far: (\d+) PASS, (\d+) FAIL' })
        if ($failLines.Count -gt 0) { $reasons += ('driver.log has ' + $failLines.Count + ' assertion FAIL line(s)') }
        elseif ($sumLines.Count -eq 0) { $reasons += 'driver.log has no assertion summary' }
        else {
            [void]($sumLines[-1] -match 'assertions so far: (\d+) PASS, (\d+) FAIL')
            if ([int]$Matches[2] -gt 0) { $reasons += ('driver.log reports ' + $Matches[2] + ' assertion FAIL') }
        }
        if (@($log | Where-Object { $_ -match 'REAL DB CHANGED' }).Count -gt 0) { $reasons += 'the real-DB guard reports a CHANGE (REAL DB CHANGED)' }
        elseif (@($log | Where-Object { $_ -match 'REAL DB unchanged' }).Count -eq 0) { $reasons += 'the real-DB guard did not report (no "REAL DB unchanged" line)' }
    }

    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $durText = (& $ffprobe -v error -show_entries format=duration -of csv=p=0 $compose.SilentPath | Select-Object -First 1)
    $ErrorActionPreference = $saved
    $duration = [double]::Parse(([string]$durText).Trim(), $inv)
    if ($duration -lt $GoodMinSeconds -or $duration -gt $GoodMaxSeconds) {
        $reasons += ('final duration ' + (Format-Clock $duration) + ' (' + (Format-Num $duration) + ' s) is outside 5:00-7:45')
    }

    if ($reasons.Count -eq 0) { $line = 'RUN GOOD (final duration ' + (Format-Clock $duration) + ')' }
    else { $line = 'RUN NOT GOOD: ' + ($reasons -join '; ') }
    Write-TextFile (Join-Path $runDir 'verdict.txt') ($line + "`r`n")
    return @{ Good = ($reasons.Count -eq 0); Line = $line }
}

# ---------------------------------------------------------------- main

try {
    Set-Location $RepoRoot
    Initialize-Toolchain
    if (-not [string]::IsNullOrWhiteSpace($ComposeOnly) -and $DryRun) { throw '-ComposeOnly and -DryRun cannot be combined.' }
    $demoRoot = Join-Path $RepoRoot 'artifacts\demo'
    $stamp = Get-Date -Format 'yyyyMMdd-HHmm'

    if (-not [string]::IsNullOrWhiteSpace($ComposeOnly)) {
        $runDir = (Resolve-Path $ComposeOnly).Path
        $ffmpeg = Find-Ffmpeg $FfmpegPath
        $ffprobe = Find-Ffprobe $ffmpeg
        $version = Get-AppVersion $RepoRoot
        Write-Step ('compose only: ' + $runDir + ' (version ' + $version + ')')
        $compose = Invoke-Compose $runDir $RepoRoot $ffmpeg $ffprobe ([bool]$NoVoice) $version
        $verdict = Get-Verdict $runDir $ffprobe $compose
        Write-Host $verdict.Line
        if (-not $verdict.Good) { exit 1 }
        exit 0
    }

    $ffmpeg = $null
    $ffprobe = $null
    if (-not $DryRun) {
        $ffmpeg = Find-Ffmpeg $FfmpegPath
        $ffprobe = Find-Ffprobe $ffmpeg
    }
    $runName = if ($DryRun) { 'dryrun-' + $stamp } else { $stamp }
    $runDir = Join-Path $demoRoot $runName
    if (Test-Path $runDir) { throw "Run folder already exists: $runDir (wait a minute or remove it)." }
    New-Item -ItemType Directory -Path $runDir | Out-Null

    Write-Step 'build Release solution'
    $dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
    $log = Join-Path $runDir 'build-app.log'
    $code = Invoke-Native $dotnet ('build ' + (Quote-Arg (Join-Path $RepoRoot 'WindowsFormsApplication3.sln')) + ' --configuration Release -v minimal') $log $RepoRoot
    if ($code -ne 0) { Show-LogTail $log 12; throw "Release build failed (exit $code); see $log" }
    Write-Step 'build DemoDriver'
    $log = Join-Path $runDir 'build-driver.log'
    $code = Invoke-Native $dotnet ('build ' + (Quote-Arg (Join-Path $RepoRoot 'tools\DemoDriver\DemoDriver.csproj')) + ' --configuration Release -v minimal') $log $RepoRoot
    if ($code -ne 0) { Show-LogTail $log 12; throw "DemoDriver build failed (exit $code); see $log" }

    $version = Get-AppVersion $RepoRoot
    Write-Step ('app version ' + $version)
    $driver = Join-Path $RepoRoot 'tools\DemoDriver\bin\Release\net48\DemoDriver.exe'
    if (-not (Test-Path $driver)) { throw "DemoDriver.exe not found: $driver" }

    $drvArgs = @('--mode', 'all', '--out', $runDir)
    if ($DryRun) { $drvArgs += '--dry-run' }
    else {
        $drvArgs += @('--record', (Join-Path $runDir 'raw.mkv'), '--ffmpeg', $ffmpeg)
    }
    if ($NoVoice) { $drvArgs += '--no-voice' }
    if (-not [string]::IsNullOrWhiteSpace($Voice)) { $drvArgs += @('--voice', $Voice) }

    Write-Host ''
    Write-Host '*** DemoDriver takes over the mouse and keyboard for about 9 minutes. Hands off until it finishes. ***'
    Write-Host ''
    $driverExit = Invoke-DriverWithGuard $driver $drvArgs

    if ($driverExit -ne 0) { throw "DemoDriver exited with code $driverExit; see $(Join-Path $runDir 'driver.log'). Nothing was composed." }

    if ($DryRun) {
        Write-Host ('Dry run finished (no capture, no compose): ' + $runDir)
        exit 0
    }

    $compose = Invoke-Compose $runDir $RepoRoot $ffmpeg $ffprobe ([bool]$NoVoice) $version
    $verdict = Get-Verdict $runDir $ffprobe $compose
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
