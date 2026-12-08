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
$inv = [System.Globalization.CultureInfo]::InvariantCulture

$GoodMinSeconds = 300.0        # 5:00
$GoodMaxSeconds = 465.0        # 7:45
$SceneRatioMin = 0.70
$SceneRatioMax = 1.30
$DeadAirLimit = 2.5
$MinChapterSeconds = 10.0
$CaptionFontSize = 40
$CaptionMaxWidth = 1760

# ---------------------------------------------------------------- helpers

function Write-Step([string]$text) { Write-Host ('=== ' + $text) }

function Format-Num([double]$value) { return $value.ToString('0.###', $inv) }

function Quote-Arg([string]$value) { return '"' + $value + '"' }

function Write-TextFile([string]$path, [string]$text) {
    # UTF-8 without BOM (a BOM would be drawn by drawtext).
    $enc = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($path, $text, $enc)
}

function Invoke-Native([string]$file, [string]$arguments, [string]$logPath, [string]$workDir) {
    # Runs a native program, stdout+stderr go to $logPath, returns the exit code.
    # Waits for THIS process only (WaitForExit), never for descendants: Start-Process -Wait on PS 5.1 also waits
    # for every child, and "dotnet build" leaves MSBuild nodes and the compiler server alive for minutes.
    $errPath = $logPath + '.err'
    $p = Start-Process -FilePath $file -ArgumentList $arguments -WorkingDirectory $workDir -NoNewWindow -PassThru `
        -RedirectStandardOutput $logPath -RedirectStandardError $errPath
    $null = $p.Handle          # keep the handle so ExitCode is available after the exit
    $p.WaitForExit()
    $code = $p.ExitCode
    # Leftover node processes may still hold the files open: read with sharing, and keep the .err file if it cannot be removed.
    try {
        if (Test-Path $errPath) {
            $fs = New-Object System.IO.FileStream($errPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, ([System.IO.FileShare]'ReadWrite, Delete'))
            $reader = New-Object System.IO.StreamReader($fs)
            $errText = $reader.ReadToEnd()
            $reader.Dispose()
            [System.IO.File]::AppendAllText($logPath, $errText)
            Remove-Item $errPath -Force -ErrorAction SilentlyContinue
        }
    }
    catch { }
    return $code
}

function Invoke-NativeLive([string]$file, [string[]]$arguments) {
    # Runs a native program with its output on the console; returns the exit code. Success is decided only by the exit
    # code: in a host that captures stderr PS 5.1 turns every stderr line into an ErrorRecord, which must never become a
    # terminating error under $ErrorActionPreference = 'Stop'.
    $saved = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $file @arguments | Out-Host
        return $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $saved }
}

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
function Show-LogTail([string]$path, [int]$count) {
    if (Test-Path $path) { Get-Content $path -Tail $count | ForEach-Object { Write-Host ('  | ' + $_) } }
}

function Initialize-Toolchain {
    $userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
    if (Test-Path $userDotnet) {
        $env:DOTNET_ROOT = $userDotnet
        $env:PATH = "$userDotnet;$env:PATH"
    }
}

function Find-Ffmpeg([string]$explicit) {
    if (-not [string]::IsNullOrWhiteSpace($explicit)) {
        if (-not (Test-Path $explicit)) { throw "ffmpeg not found at -FfmpegPath '$explicit'." }
        return (Resolve-Path $explicit).Path
    }
    $cmd = Get-Command ffmpeg.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $link = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links\ffmpeg.exe'
    if (Test-Path $link) { return $link }
    $pkgRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-Path $pkgRoot) {
        $hit = Get-ChildItem -Path $pkgRoot -Directory -Filter 'Gyan.FFmpeg*' -ErrorAction SilentlyContinue |
            ForEach-Object { Get-ChildItem -Path $_.FullName -Recurse -Filter ffmpeg.exe -ErrorAction SilentlyContinue } |
            Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    throw 'ffmpeg.exe not found. Install it (winget install Gyan.FFmpeg) or pass -FfmpegPath.'
}

function Find-Ffprobe([string]$ffmpeg) {
    $beside = Join-Path (Split-Path $ffmpeg -Parent) 'ffprobe.exe'
    if (Test-Path $beside) { return $beside }
    $cmd = Get-Command ffprobe.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw 'ffprobe.exe not found beside ffmpeg or on PATH.'
}

function Get-AppVersion([string]$repoRoot) {
    $exe = Join-Path $repoRoot 'WindowsFormsApplication3\bin\Release\net48\WindowsFormsApplication3.exe'
    if (-not (Test-Path $exe)) { throw "Release app not found: $exe (build the Release solution first)." }
    $raw = (Get-Item $exe).VersionInfo.FileVersion
    $parts = @($raw.Split('.'))
    if ($parts.Count -lt 3) { throw "Unexpected FileVersion '$raw' on $exe." }
    return ($parts[0] + '.' + $parts[1] + '.' + $parts[2])
}

function Get-RealDbSnapshot {
    $path = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'PizzaExpress\orders.db'
    if (-not (Test-Path $path)) { return ($path + ' | missing') }
    $fi = Get-Item $path
    return ($path + ' | ' + $fi.Length + ' bytes | last-write ticks ' + $fi.LastWriteTimeUtc.Ticks)
}

function Get-TableRows([string[]]$lines, [string]$section) {
    # Rows (as trimmed cell arrays) of the first pipe table in "## <section>", header and separator rows dropped.
    $in = $false
    $rows = @()
    foreach ($l in $lines) {
        if ($l -match '^## ') { $in = ($l.Trim() -eq ('## ' + $section)); continue }
        if ($in -and $l.TrimStart().StartsWith('|')) {
            $cells = @($l.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim() })
            if ($cells[0] -match '^-+$') { continue }
            $rows += , $cells
        }
    }
    if ($rows.Count -lt 2) { throw "Storyboard section '$section' has no table." }
    return , @($rows[1..($rows.Count - 1)])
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

function Read-ValidationSummary([string]$repoRoot) {
    # Newest TestResults\validate-*\summary.txt; every step must be PASS (the trust card states measured numbers).
    $summary = Get-ChildItem -Path (Join-Path $repoRoot 'TestResults') -Directory -Filter 'validate-*' -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'summary.txt' } | Where-Object { Test-Path $_ } |
        ForEach-Object { Get-Item $_ } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $summary) { throw 'No TestResults\validate-*\summary.txt found. Run scripts\Validate-Release.ps1 first; the trust card needs measured numbers.' }
    $rows = @()
    foreach ($l in (Get-Content $summary.FullName)) {
        if ($l -match '^(\S+)\s+(\S+)\s+([\d.]+)\s*(.*)$') { $rows += @{ Step = $Matches[1]; Result = $Matches[2]; Details = $Matches[4] } }
    }
    if ($rows.Count -eq 0) { throw "No step rows in $($summary.FullName)." }
    $bad = @($rows | Where-Object { $_.Result -ne 'PASS' })
    if ($bad.Count -gt 0) {
        throw ("Refusing to compose the trust card: " + $summary.FullName + ' has non-PASS steps: ' + (($bad | ForEach-Object { $_.Step + '=' + $_.Result }) -join ', '))
    }
    $tests = $rows | Where-Object { $_.Step -eq 'tests-debug' } | Select-Object -First 1
    $cov = $rows | Where-Object { $_.Step -eq 'coverage-gate' } | Select-Object -First 1
    if (-not $tests -or $tests.Details -notmatch 'tests (\d+)/(\d+) passed') { throw "No 'tests-debug' count in $($summary.FullName)." }
    $testCount = $Matches[1]
    if ($Matches[1] -ne $Matches[2]) { throw "tests-debug is not fully passing ($($Matches[1])/$($Matches[2])) in $($summary.FullName)." }
    if (-not $cov -or $cov.Details -notmatch 'coverage ([\d.]+)% line rate \(gate (\d+)%\)') { throw "No 'coverage-gate' figures in $($summary.FullName)." }
    return @{ Tests = $testCount; Coverage = $Matches[1]; Gate = $Matches[2]; Source = $summary.FullName }
}

function Format-Clock([double]$seconds) {
    $s = [int][math]::Floor($seconds)
    if ($s -ge 3600) { return ('{0}:{1:00}:{2:00}' -f [math]::Floor($s / 3600), [math]::Floor(($s % 3600) / 60), ($s % 60)) }
    return ('{0}:{1:00}' -f [math]::Floor($s / 60), ($s % 60))
}

function Format-Srt([double]$seconds) {
    $ms = [int64][math]::Round($seconds * 1000)
    return ('{0:00}:{1:00}:{2:00},{3:000}' -f [math]::Floor($ms / 3600000), [math]::Floor(($ms % 3600000) / 60000), [math]::Floor(($ms % 60000) / 1000), ($ms % 1000))
}

function New-Measurer([int]$fontSize) {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $font = New-Object System.Drawing.Font('Segoe UI', [single]$fontSize, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    return {
        param([string]$text)
        $size = New-Object System.Drawing.Size(20000, 200)
        $flags = [System.Windows.Forms.TextFormatFlags]::NoPadding
        return [System.Windows.Forms.TextRenderer]::MeasureText($text, $font, $size, $flags).Width
    }.GetNewClosure()
}

function Get-WrappedCaption([string]$text, $measure, [int]$maxWidth) {
    # One line when it fits, else the most balanced two-line split that fits; fails rather than overflow the band.
    if ((& $measure $text) -le $maxWidth) { return $text }
    $words = @($text.Split(' '))
    $best = $null
    $bestWidth = [int]::MaxValue
    for ($i = 1; $i -lt $words.Count; $i++) {
        $a = ($words[0..($i - 1)] -join ' ')
        $b = ($words[$i..($words.Count - 1)] -join ' ')
        $w = [math]::Max((& $measure $a), (& $measure $b))
        if ($w -le $maxWidth -and $w -lt $bestWidth) { $bestWidth = $w; $best = $a + "`n" + $b }
    }
    if ($null -eq $best) { throw "Caption does not fit in two lines of $maxWidth px: $text" }
    return $best
}

function Get-ChapterList($timeline) {
    # YouTube ignores the list when any chapter is under 10 s: the title and closing cards fold into their neighbours.
    $scenes = @($timeline.scenes | Sort-Object scene)
    $chapters = @()
    foreach ($s in $scenes) {
        if ($s.scene -eq 0 -or $s.scene -eq 10) { continue }
        $title = ([string]$s.title) -replace '\s*\(card\)\s*$', ''
        $start = [double]$s.start
        if ($chapters.Count -eq 0) { $start = 0.0 }
        $chapters += , @{ Start = $start; Title = $title }
    }
    $total = [double]($scenes | Where-Object { $_.scene -eq 10 } | Select-Object -First 1).end
    $kept = @()
    for ($i = 0; $i -lt $chapters.Count; $i++) {
        $next = if ($i + 1 -lt $chapters.Count) { $chapters[$i + 1].Start } else { $total }
        if (($next - $chapters[$i].Start) -lt $MinChapterSeconds -and $kept.Count -gt 0) {
            Write-Host ("  note: chapter '" + $chapters[$i].Title + "' is under 10 s and is folded into the previous chapter")
            continue
        }
        $kept += , $chapters[$i]
    }
    return $kept
}

# ---------------------------------------------------------------- compose

function Get-CardFilters([string]$cardName, [string[]]$texts, [int[]]$sizes, [string]$composeDir, [string]$fontR, [string]$fontB) {
    # drawtext chain for one card: first line bold, block centred in the 960 px area above the caption band.
    $lineHeights = @()
    for ($i = 0; $i -lt $texts.Count; $i++) {
        $h = $sizes[$i] * 1.45
        if ($i -eq 0 -and $texts.Count -gt 1) { $h = $sizes[$i] * 1.9 }
        $lineHeights += $h
    }
    $total = ($lineHeights | Measure-Object -Sum).Sum
    $y = (960 - $total) / 2
    $parts = @()
    for ($i = 0; $i -lt $texts.Count; $i++) {
        $file = 'card-' + $cardName + '-' + ($i + 1) + '.txt'
        Write-TextFile (Join-Path $composeDir $file) $texts[$i]
        $font = if ($i -eq 0) { $fontB } else { $fontR }
        $color = if ($i -eq 0) { 'white' } else { '0xFFE8D6' }
        $parts += ("drawtext=fontfile='" + $font + "':textfile=compose/" + $file + ":expansion=none:fontsize=" + $sizes[$i] +
            ":fontcolor=" + $color + ":x=(w-text_w)/2:y=" + (Format-Num $y))
        $y += $lineHeights[$i]
    }
    return ($parts -join ',')
}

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
    $capParts = @()
    $srt = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $ln = $lines[$i]
        $a = [double]$ln.start
        $b = [double]$ln.audioEnd + 0.25
        if ($i + 1 -lt $lines.Count) { $b = [math]::Min($b, [double]$lines[$i + 1].start - 0.02) }
        if ($b -gt $total) { $b = $total }
        $wrapped = Get-WrappedCaption ([string]$ln.text) $measure $CaptionMaxWidth
        $file = 'cap-' + ('{0:00}' -f ($i + 1)) + '.txt'
        Write-TextFile (Join-Path $composeDir $file) $wrapped
        $capParts += ("drawtext=fontfile='" + $fontR + "':textfile=compose/" + $file + ":expansion=none:fontsize=" + $CaptionFontSize +
            ":fontcolor=white:line_spacing=6:x=(w-text_w)/2:y=960+(120-text_h)/2:enable='between(t," + (Format-Num $a) + "," + (Format-Num $b) + ")'")
        [void]$srt.Append(($i + 1).ToString() + "`r`n" + (Format-Srt $a) + ' --> ' + (Format-Srt $b) + "`r`n" + [string]$ln.text + "`r`n`r`n")
    }

    # Video filtergraph. Everything is drawn in RGB; one final conversion to BT.709 yuv420p.
    $d0 = $s1Start
    $d2 = $s10Start - $captureEnd
    $d3 = $total - $s10Start
    $bg = 'color=c=' + $brand + ':s=1920x1080:r=30:d='
    $graph = New-Object System.Text.StringBuilder
    [void]$graph.Append($bg + (Format-Num $d0) + ',format=rgb24,setsar=1,' + $titleChain + "[v0];`n")
    [void]$graph.Append('[0:v]trim=start=' + (Format-Num $s1Start) + ':end=' + (Format-Num $captureEnd) + ',setpts=PTS-STARTPTS,fps=30,' +
        'scale=w=1920:h=960:force_original_aspect_ratio=decrease:force_divisible_by=2,format=rgb24,' +
        'pad=1920:1080:trunc((ow-iw)/4)*2:0:color=' + $brand + ",setsar=1[v1];`n")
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
        $inputs = ''
        $afg = New-Object System.Text.StringBuilder
        $labels = ''
        $n = 0
        foreach ($ln in $lines) {
            $wav = Join-Path $runDir ('narration\' + [string]$ln.id + '.wav')
            if (-not (Test-Path $wav)) { throw "Narration WAV missing: $wav (compose with -NoVoice, or re-run the recording)." }
            $n++
            $inputs += ' -i ' + (Quote-Arg ('narration/' + [string]$ln.id + '.wav'))
            $ms = [int][math]::Round([double]$ln.start * 1000)
            [void]$afg.Append('[' + $n + ':a]aformat=sample_fmts=fltp:sample_rates=48000:channel_layouts=stereo,adelay=' + $ms + ":all=1[a$n];`n")
            $labels += "[a$n]"
        }
        [void]$afg.Append($labels + 'amix=inputs=' + $n + ':normalize=0:duration=longest,apad[aout]')
        Write-TextFile (Join-Path $composeDir 'audio.fgs') $afg.ToString()
        $log = Join-Path $runDir 'ffmpeg-audio.log'
        $voicedPath = Join-Path $runDir $voicedName
        $durText = Format-Num $total
        $args2 = '-y -hide_banner -nostats -i ' + (Quote-Arg $silentName) + $inputs + ' -/filter_complex compose/audio.fgs -map 0:v -map "[aout]" ' +
            '-c:v copy -c:a aac -b:a 192k -t ' + $durText + ' -movflags +faststart ' + (Quote-Arg $voicedName)
        $code = Invoke-Native $ffmpeg $args2 $log $runDir
        if ($code -ne 0 -or -not (Test-Path $voicedPath)) { Show-LogTail $log 12; throw "ffmpeg audio mux failed (exit $code); see $log" }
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
