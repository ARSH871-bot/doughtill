<#
.SYNOPSIS
  Functions shared by scripts\Record-Demo.ps1 and scripts\Make-HiringVideo.ps1 (dot-source this file).

.DESCRIPTION
  Process helpers (Invoke-Native, Invoke-NativeLive), tool lookup (Find-Ffmpeg, Find-Ffprobe), the validation summary
  reader, caption measuring and wrapping, and the compose building blocks (fit filter, caption filters, narration mix).
  The callers own $ErrorActionPreference. This file only defines functions and two shared script-scope values:
  $inv (invariant culture, read by Format-Num) and $MinChapterSeconds (read by Get-ChapterList).
#>

$inv = [System.Globalization.CultureInfo]::InvariantCulture
$MinChapterSeconds = 10.0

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

function Read-ValidationSummary([string]$repoRoot) {
    # Newest TestResults\validate-*\summary.txt; every step must be PASS (the trust card states measured numbers).
    # Returns @{ Tests; Coverage; Gate; Package (X.Y.Z of the smoke-tested zip, or $null); Source (the file) }.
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
    # A partial run (for example only the build and one test step) must never feed the numbers on screen.
    $required = @('build-debug', 'build-release', 'tests-debug', 'coverage-gate', 'tests-release', 'package', 'package-smoke', 'screenshots')
    $missing = @($required | Where-Object { $name = $_; -not @($rows | Where-Object { $_.Step -eq $name -and $_.Result -eq 'PASS' }).Count })
    if ($missing.Count -gt 0) {
        throw ("Refusing to use " + $summary.FullName + ': these required steps are missing or not PASS: ' + ($missing -join ', '))
    }
    $tests = $rows | Where-Object { $_.Step -eq 'tests-debug' } | Select-Object -First 1
    $cov = $rows | Where-Object { $_.Step -eq 'coverage-gate' } | Select-Object -First 1
    if (-not $tests -or $tests.Details -notmatch 'tests (\d+)/(\d+) passed') { throw "No 'tests-debug' count in $($summary.FullName)." }
    $testCount = $Matches[1]
    if ($Matches[1] -ne $Matches[2]) { throw "tests-debug is not fully passing ($($Matches[1])/$($Matches[2])) in $($summary.FullName)." }
    if (-not $cov -or $cov.Details -notmatch 'coverage ([\d.]+)% line rate \(gate (\d+)%\)') { throw "No 'coverage-gate' figures in $($summary.FullName)." }
    $coverage = $Matches[1]
    $gate = $Matches[2]
    # Package: the version of the portable zip the smoke step tested (which build the numbers belong to), or $null.
    $package = $null
    $smoke = $rows | Where-Object { $_.Step -eq 'package-smoke' } | Select-Object -First 1
    if ($smoke -and $smoke.Details -match 'PizzaExpress-(\d+\.\d+\.\d+)-portable\.zip') { $package = $Matches[1] }
    return @{ Tests = $testCount; Coverage = $coverage; Gate = $gate; Package = $package; Source = $summary.FullName }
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

function Get-FitFilter([string]$brand) {
    # Scales the footage to fit 1920x960 (never upscaled past the box, even dimensions) and pads it onto the brand
    # colour of the full 1920x1080 frame, centred horizontally, above the caption band. $brand is '0xRRGGBB'.
    return ('scale=w=1920:h=960:force_original_aspect_ratio=decrease:force_divisible_by=2,format=rgb24,' +
        'pad=1920:1080:trunc((ow-iw)/4)*2:0:color=' + $brand + ',setsar=1')
}

function Get-CaptionFilterParts($lines, $measure, [double]$total, [string]$composeDir, [string]$fontR, [int]$fontSize, [int]$maxWidth) {
    # One drawtext part and one SRT cue per timeline line. Window = line start .. audio end (+0.25 s), never
    # overlapping the next line and never past $total. Writes cap-NN.txt into $composeDir.
    # Returns @{ Parts = string[]; Srt = StringBuilder }.
    $capParts = @()
    $srt = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $ln = $lines[$i]
        $a = [double]$ln.start
        $b = [double]$ln.audioEnd + 0.25
        if ($i + 1 -lt $lines.Count) { $b = [math]::Min($b, [double]$lines[$i + 1].start - 0.02) }
        if ($b -gt $total) { $b = $total }
        $wrapped = Get-WrappedCaption ([string]$ln.text) $measure $maxWidth
        $file = 'cap-' + ('{0:00}' -f ($i + 1)) + '.txt'
        Write-TextFile (Join-Path $composeDir $file) $wrapped
        $capParts += ("drawtext=fontfile='" + $fontR + "':textfile=compose/" + $file + ":expansion=none:fontsize=" + $fontSize +
            ":fontcolor=white:line_spacing=6:x=(w-text_w)/2:y=960+(120-text_h)/2:enable='between(t," + (Format-Num $a) + "," + (Format-Num $b) + ")'")
        [void]$srt.Append(($i + 1).ToString() + "`r`n" + (Format-Srt $a) + ' --> ' + (Format-Srt $b) + "`r`n" + [string]$ln.text + "`r`n`r`n")
    }
    return @{ Parts = $capParts; Srt = $srt }
}

function Invoke-NarrationMix([string]$runDir, [string]$composeDir, [string]$ffmpeg, $lines, [double]$total, [string]$silentName, [string]$voicedName) {
    # Places every narration\<id>.wav at its line start, mixes without the 1/N level drop and muxes the result onto the
    # finished silent video (video stream copied). Writes compose\audio.fgs and ffmpeg-audio.log. Returns the voiced path.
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
    return $voicedPath
}