# v2.66.0 First-Run Readiness Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix encoding corruption that produces mojibake in compiled user-facing text, add a first-run guide, pin the fresh-directory startup chain with a test, and release v2.66.0.

**Architecture:** Targeted ASCII/escape replacements in four UTF-8-without-BOM source files (no BOM added); one new integrated test class; two new or modified documentation files; version bump and CHANGELOG entry.

**Tech Stack:** C# / .NET Framework 4.8 WinForms, MSTest 3.3.1 + NSubstitute 5.1.0, vstest.console.exe via `.\scripts\Run-Tests.ps1` (never `dotnet test`), PowerShell 5.1.

---

## File Map

| Action | File | Task |
|--------|------|------|
| Modify | README.md | 1 |
| Modify | CLAUDE.md | 1 |
| Modify | PROJECT_HANDOFF.md | 1 |
| Modify | WindowsFormsApplication3/Program.cs | 2 |
| Modify | WindowsFormsApplication3/Forms/SettingsForm.cs | 2 |
| Modify | WindowsFormsApplication3/OrderHistoryForm.cs | 2 |
| Modify | WindowsFormsApplication3/Config/AppConfig.cs | 2 |
| Create | PizzaExpress.Tests/Tests/StartupReadinessTests.cs | 3 |
| Create | FIRST-RUN.md | 4 |
| Modify | scripts/Package-PortableRelease.ps1 | 4 |
| Modify | WindowsFormsApplication3/Properties/AssemblyInfo.cs | 5 |
| Modify | CHANGELOG.md | 5 |

---

### Task 1: Repo-truth update

**Files:**
- Modify: `README.md`
- Modify: `CLAUDE.md`
- Modify: `PROJECT_HANDOFF.md`

Test count after this task: 526 (no change).

- [ ] **Step 1.1: Update README.md badge lines**

Current lines 4-5:
```
![Version](https://img.shields.io/badge/version-2.62.0-brightgreen)
![Tests](https://img.shields.io/badge/tests-498%20passing-success)
```

Replace line 4 using Edit tool:
- old: `version-2.62.0-brightgreen`
- new: `version-2.65.0-brightgreen`

Replace line 5 using Edit tool:
- old: `tests-498%20passing-success`
- new: `tests-526%20passing-success`

- [ ] **Step 1.2: Update CLAUDE.md "Current Verified Handoff" section**

The current handoff line (around line 50) reads:
```
- Current working version: `v2.63.0`. CI-verified green (run 26158302385): 508/508 tests, 96.9% package coverage, Release workflow 26158302414 green, ZIP + .sha256 assets uploaded.
```

Replace it with:
```
- Current working version: `v2.65.0`. CI-verified green (run 26267480166): 526/526 tests, 96.9% package coverage, Release workflow 26267480996 green, ZIP + .sha256 assets uploaded.
```

Also update the validation command expected count. Current line (around line 66):
```
Expected: 508 tests passing. Coverage gate: 75% line-rate on WindowsFormsApplication3 (currently 96.9% per CI).
```

Replace with:
```
Expected: 526 tests passing. Coverage gate: 75% line-rate on WindowsFormsApplication3 (currently 96.9% per CI).
```

While editing, scan for any em dash characters (U+2014, the long dash that looks wider than a hyphen)
and replace with ` - ` (space-hyphen-space, ASCII).

- [ ] **Step 1.3: Update PROJECT_HANDOFF.md "Latest Verified State" section**

Current "Latest Verified State" block (around lines 28-35):
```
Verified on 2026-05-20 from this workspace.

- Current `master` / `origin/master`: `v2.63.0` -- CI-verified green (run 26158302385).
- Commit title: `v2.63.0: extract ReceiptOptionsDialog from Form1; 10 new tests (508 total)`.
- Previous CI-verified baseline: `v2.62.0` (CI green, run 26066333718).
- Pre-push validation: Debug 508/508 passed, Release 508/508 passed, coverage gate passed, portable package smoke passed.
- Coverage gate: passed (75% threshold, 96.9% actual on WindowsFormsApplication3 package per CI).
- Coverage plateau: remaining gaps are Main(), SaveFileDialog/OpenFileDialog blocks (including new SaveReceiptText helper), print preview, auto-generated Settings -- all untestable headlessly.
```

Replace with:
```
Verified on 2026-05-22 from this workspace.

- Current `master` / `origin/master`: `v2.65.0` -- CI-verified green (run 26267480166).
- Commit title: `v2.65.0: extract LiveTotalService; 9 new tests (526 total)`.
- Previous CI-verified baseline: `v2.64.0`.
- Pre-push validation: Debug 526/526 passed, Release 526/526 passed, coverage gate passed, portable package smoke passed.
- Coverage gate: passed (75% threshold, 96.9% actual on WindowsFormsApplication3 package per CI).
- Release: https://github.com/ARSH871-bot/pizza-ordering-system/releases/tag/v2.65.0 (run 26267480996 green, ZIP + sha256 published).
- Coverage plateau: remaining gaps are Main(), SaveFileDialog/OpenFileDialog blocks, print preview, auto-generated Settings -- all untestable headlessly.
```

Also update the "Public Release State" section (around lines 39-41) to reflect the latest tag:
```
- Latest verified tag: `v2.65.0` CI green (run 26267480166). Verified baseline.
- Commit: 0ba8cd44a4aef93927cff1cb6bcef4a300364877
```

While editing, replace any em dash or non-ASCII characters with ASCII equivalents.

- [ ] **Step 1.4: Verify test count is still 526**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 526/526 passed. No failures.

- [ ] **Step 1.5: Commit**

```powershell
git add README.md CLAUDE.md PROJECT_HANDOFF.md
git commit -m "docs: update repo-truth to v2.65.0 / 526 tests"
```

Expected: commit created cleanly.

---

### Task 2: Encoding fix - string literals and comment decorators

**Files:**
- Modify: `WindowsFormsApplication3/Program.cs`
- Modify: `WindowsFormsApplication3/Forms/SettingsForm.cs`
- Modify: `WindowsFormsApplication3/OrderHistoryForm.cs`
- Modify: `WindowsFormsApplication3/Config/AppConfig.cs`

**Background:** All four files are UTF-8 encoded without BOM. The .NET Framework csc.exe
compiler reads no-BOM files using the Windows-1252 system default code page on English Windows.
Non-ASCII characters in string literals compile as their Windows-1252 misinterpretation,
producing mojibake in the running binary. Comments are not compiled into the binary but are
cleaned up for source readability while the files are open.

Do NOT add a UTF-8 BOM to these files. The targeted ASCII/escape approach is safer.

**Pre-check:** Confirm no tests assert on the current non-ASCII string values:

```powershell
Select-String -Path "PizzaExpress.Tests\**\*.cs" -Pattern "Pizza Express|Manawat|arrow|triangle" -Recurse
```

Expected: any matches are structural (calls, comments) not string value assertions.

Test count after this task: 526 (no change -- pure string content fix, no logic change).

- [ ] **Step 2.1: Fix Program.cs**

File: `WindowsFormsApplication3/Program.cs`

**String literal fix (line 66):** The fourth argument to `MessageBox.Show` contains an em dash
character (U+2014) between "Express" and "Unexpected". The surrounding context is:

```csharp
            MessageBox.Show(
                $"An unexpected error occurred and has been logged.\n\n" +
                $"Error: {e.Exception.Message}\n\n" +
                $"Crash log saved to:\n{CrashLogPath()}",
```

The title argument (fourth argument) must become:
```csharp
                "Pizza Express - Unexpected Error",
```

Use the Edit tool. The old_string to match is the title argument line (it currently contains
the em dash U+2014 between "Express" and "Unexpected"). The new_string is the line above.

**Comment decorator fix:** The file contains section headers using U+2500 box-drawing
characters (the horizontal line character that looks like a longer dash). Replace all runs
of box-drawing characters in the U+2500-U+257F range with two ASCII dashes.

Run this PowerShell to do the replacement without adding a BOM:

```powershell
$p = "WindowsFormsApplication3\Program.cs"
$enc = New-Object System.Text.UTF8Encoding $false
$text = [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8)
$text = [System.Text.RegularExpressions.Regex]::Replace($text, '[\u2500-\u257F]+', '--')
[System.IO.File]::WriteAllText($p, $text, $enc)
```

The pattern '[\u2500-\u257F]+' is standard .NET regex syntax for the box-drawing Unicode block.
In a PowerShell single-quoted string, the box-drawing chars are passed literally to the .NET regex engine,
which interprets \uXXXX escapes correctly.

**Verify:** The result must contain no non-ASCII bytes:

```powershell
$bytes = [System.IO.File]::ReadAllBytes("WindowsFormsApplication3\Program.cs")
$nonAscii = $bytes | Where-Object { $_ -gt 127 }
Write-Host "Non-ASCII bytes remaining: $($nonAscii.Count)"
```

Expected: `Non-ASCII bytes remaining: 0`

- [ ] **Step 2.2: Fix SettingsForm.cs**

File: `WindowsFormsApplication3/Forms/SettingsForm.cs`

**String literal fix (line 49):** The `Text` assignment in `BuildUi()` contains an em dash
(U+2014) between "Express" and "Settings". The line currently reads (with em dash):

```csharp
            Text            = "Pizza Express [em-dash] Settings";
```

Use the Edit tool to replace it with:

```csharp
            Text            = "Pizza Express - Settings";
```

The old_string to match is `Text            = "Pizza Express ` followed by the em dash
character and `Settings";`. Since the Edit tool reads the file directly, you can copy
the line from the file to construct old_string.

**Comment decorator fix:** Same PowerShell approach as Step 2.1:

```powershell
$p = "WindowsFormsApplication3\Forms\SettingsForm.cs"
$enc = New-Object System.Text.UTF8Encoding $false
$text = [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8)
$text = [System.Text.RegularExpressions.Regex]::Replace($text, '[\u2500-\u257F]+', '--')
[System.IO.File]::WriteAllText($p, $text, $enc)
```

**Verify:**

```powershell
$bytes = [System.IO.File]::ReadAllBytes("WindowsFormsApplication3\Forms\SettingsForm.cs")
Write-Host "Non-ASCII bytes: $(($bytes | Where-Object { $_ -gt 127 }).Count)"
```

Expected: `Non-ASCII bytes: 0`

- [ ] **Step 2.3: Fix OrderHistoryForm.cs**

File: `WindowsFormsApplication3/OrderHistoryForm.cs`

**String literal fix 1 -- column header (line 210):** The initial column header contains a
downward-pointing triangle character (U+25BC). Use Edit tool:

old_string (contains the U+25BC triangle -- read the actual line from the file):
```csharp
            _listView.Columns.Add("Date / Time [down-triangle]",  150);
```

new_string:
```csharp
            _listView.Columns.Add("Date / Time v",  150);
```

**String literal fix 2 -- sort arrow replace/append (lines 297-302):** The sort toggle code
uses U+25B2 (upward triangle) and U+25BC (downward triangle) in `.Replace()` calls and in
the conditional append. Use Edit tool:

old_string (contains actual U+25B2 and U+25BC triangle characters -- copy from file):
```csharp
                string baseName = _listView.Columns[i].Text
                    .Replace(" [up-triangle]", string.Empty)
                    .Replace(" [down-triangle]", string.Empty);
                _listView.Columns[i].Text = i == _sortColumn
                    ? baseName + (_sortAscending ? " [up-triangle]" : " [down-triangle]")
                    : baseName;
```

new_string (all ASCII):
```csharp
                string baseName = _listView.Columns[i].Text
                    .Replace(" ^", string.Empty)
                    .Replace(" v", string.Empty);
                _listView.Columns[i].Text = i == _sortColumn
                    ? baseName + (_sortAscending ? " ^" : " v")
                    : baseName;
```

Note: `[up-triangle]` and `[down-triangle]` above are placeholders for the actual U+25B2 and
U+25BC characters in the file. Copy the lines directly from the file when constructing
old_string for the Edit call.

**Comment decorator fix:**

```powershell
$p = "WindowsFormsApplication3\OrderHistoryForm.cs"
$enc = New-Object System.Text.UTF8Encoding $false
$text = [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8)
$text = [System.Text.RegularExpressions.Regex]::Replace($text, '[\u2500-\u257F]+', '--')
[System.IO.File]::WriteAllText($p, $text, $enc)
```

**Verify:**

```powershell
$bytes = [System.IO.File]::ReadAllBytes("WindowsFormsApplication3\OrderHistoryForm.cs")
Write-Host "Non-ASCII bytes: $(($bytes | Where-Object { $_ -gt 127 }).Count)"
```

Expected: `Non-ASCII bytes: 0`

- [ ] **Step 2.4: Fix AppConfig.cs**

File: `WindowsFormsApplication3/Config/AppConfig.cs`

**String literal fix (line 49):** The NZ regions list contains `"Manawatu-Whanganui"` where
the `u` after "Manawat" is actually a u-with-macron character (U+016B). Without BOM, the
compiler reads the UTF-8 encoding of U+016B (bytes 0xC5 0xAB) as Windows-1252, producing
mojibake.

The fix uses a C# Unicode escape, which is encoding-independent. The source file must
contain the literal ASCII characters: backslash, lowercase u, zero, one, six, uppercase B
immediately after "Manawat" -- forming the six-character C# escape sequence.

Use Edit tool. The old_string contains the actual u-with-macron character (U+016B) -- read
line 49 from the file to get the exact bytes. The new_string is:

```csharp
            "Manawat\u016B-Whanganui", "Marlborough", "Nelson",
```

CRITICAL -- Edit tool JSON encoding: when passing new_string to the Edit tool, you must
write the backslash-u as a double backslash in the JSON parameter: `\\u016B`. If you write
U+016B (the actual character) in the JSON, the JSON parser will convert it to the actual U+016B character,
defeating the fix. The file must contain the six literal ASCII characters that form the
C# escape: backslash, u, 0, 1, 6, B.

After the Edit, verify by reading the line back and checking the byte sequence:

```powershell
$bytes = [System.IO.File]::ReadAllBytes("WindowsFormsApplication3\Config\AppConfig.cs")
$text = [System.Text.Encoding]::ASCII.GetString($bytes | Where-Object { $_ -le 127 })
if ($text -match 'Manawat\\u016B') { Write-Host "ESCAPE OK" } else { Write-Host "ESCAPE MISSING" }
```

**Comment decorator fix:**

```powershell
$p = "WindowsFormsApplication3\Config\AppConfig.cs"
$enc = New-Object System.Text.UTF8Encoding $false
$text = [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8)
$text = [System.Text.RegularExpressions.Regex]::Replace($text, '[\u2500-\u257F]+', '--')
[System.IO.File]::WriteAllText($p, $text, $enc)
```

**Verify -- all non-ASCII gone:**

```powershell
$bytes = [System.IO.File]::ReadAllBytes("WindowsFormsApplication3\Config\AppConfig.cs")
Write-Host "Non-ASCII bytes: $(($bytes | Where-Object { $_ -gt 127 }).Count)"
```

Expected: `Non-ASCII bytes: 0`

- [ ] **Step 2.5: Run tests to confirm no regressions**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 526/526 passed. No failures.

- [ ] **Step 2.6: Commit**

```powershell
git add WindowsFormsApplication3/Program.cs `
        WindowsFormsApplication3/Forms/SettingsForm.cs `
        WindowsFormsApplication3/OrderHistoryForm.cs `
        WindowsFormsApplication3/Config/AppConfig.cs
git commit -m "fix: replace non-ASCII string literals and comment decorators in 4 source files"
```

Expected: commit created cleanly.

---

### Task 3: First-run readiness test

**Files:**
- Create: `PizzaExpress.Tests/Tests/StartupReadinessTests.cs`

Test count after this task: 527 (526 + 1).

- [ ] **Step 3.1: Create StartupReadinessTests.cs**

Create `PizzaExpress.Tests/Tests/StartupReadinessTests.cs` with this exact content:

```csharp
using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WindowsFormsApplication3.Forms;
using WindowsFormsApplication3.Infrastructure;
using WindowsFormsApplication3.Services;

namespace PizzaExpress.Tests.Tests
{
    [TestClass]
    public class StartupReadinessTests
    {
        [TestMethod]
        public void FreshDataDirectory_FullStartupChain_ReturnsExpectedDefaults()
        {
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "PizzaExpressFirstRunTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                // 1. Migrations: creates orders.db and seeds default settings
                DatabaseMigrator.Run(tempDir);
                Assert.IsTrue(File.Exists(Path.Combine(tempDir, "orders.db")));

                // 2. Default settings: SettingsRepository reads seeded values
                var settings = new SettingsRepository(tempDir);

                // 3. PIN not configured on first run: no login gate
                Assert.IsFalse(PinLoginForm.PinRequired(settings));

                // 4. Cart default prices: non-zero after seeding
                var cart = new CartService(settings);
                Assert.IsTrue(cart.GetDrinkCanPrice() > 0m);
                Assert.IsTrue(cart.GetWaterPrice()    > 0m);
                Assert.IsTrue(cart.GetSidePrice()     > 0m);

                // 5. Auto-backup on fresh directory: must not throw
                DatabaseBackupService.RunAutoBackup(tempDir);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
```

No `[DoNotParallelize]` attribute -- this is a pure infrastructure test with no WinForms
or STA requirements.

- [ ] **Step 3.2: Run tests to confirm 527 pass**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 527/527 passed. The new test must be in the pass list:
`FreshDataDirectory_FullStartupChain_ReturnsExpectedDefaults`

- [ ] **Step 3.3: Commit**

```powershell
git add PizzaExpress.Tests/Tests/StartupReadinessTests.cs
git commit -m "test: add StartupReadinessTests -- pin fresh-directory startup chain (527 total)"
```

---

### Task 4: FIRST-RUN.md and portable README reference

**Files:**
- Create: `FIRST-RUN.md` (repo root)
- Modify: `scripts/Package-PortableRelease.ps1`

FIRST-RUN.md must be ASCII-only throughout (straight apostrophes, no curly quotes, no em
dashes, no Unicode characters).

Test count after this task: 527 (no change).

- [ ] **Step 4.1: Create FIRST-RUN.md**

Create `FIRST-RUN.md` in the repo root with this exact content (all ASCII):

```
# Pizza Express - First Run Guide

## Before You Launch

### .NET Framework 4.8 Required

Pizza Express runs on .NET Framework 4.8.

- Windows 11: pre-installed. No action needed.
- Windows 10: open Settings > Apps > Optional Features.
  If .NET Framework 4.8 does not appear, download it free from
  https://dotnet.microsoft.com/download/dotnet-framework/net48

To check: open PowerShell and run:
  (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full").Release

A value of 528040 or higher means 4.8 is installed.


## Launching for the First Time

1. Extract the ZIP to any folder (Desktop, Documents, etc.).
2. Double-click WindowsFormsApplication3.exe.
3. No installer or admin rights required.

On first launch the app automatically:
- Creates a local database at %APPDATA%\PizzaExpress\orders.db
- Seeds default menu prices (can be changed in Settings)
- Runs an initial daily backup (see Automatic Backups below)

Nothing is stored inside the application folder.


## Where Your Data Lives

All persistent data is stored in:

  %APPDATA%\PizzaExpress\

  orders.db     All orders, settings, and menu prices
  Logs\         Crash logs (written only on error)
  Backups\      Daily automatic backups (last 7 kept)

To open this folder: press Win+R, type %APPDATA%\PizzaExpress, press Enter.


## Default Settings

On a fresh install the following defaults are active:

  Small pizza       $4.00
  Medium pizza      $7.00
  Large pizza       $10.00
  Extra Large pizza $13.00
  Topping           $0.75
  Canned drink      $1.45
  Water             $1.25
  Side              $3.00
  Delivery estimate 30 minutes
  Staff PIN         Not configured (no login required)

Change any price in Settings (menu bar > Settings).


## Staff PIN (Optional)

By default no PIN is configured and the app launches directly to the order screen.

To enable PIN protection: open Settings, scroll to Staff PIN, enter a 4-12 digit PIN,
and click Save. From the next launch, a PIN prompt appears before the order screen.

To remove the PIN: open Settings, clear the Staff PIN field, and click Save.


## Automatic Backups

The app creates one backup per day and keeps the last 7. Backups are stored at:

  %APPDATA%\PizzaExpress\Backups\

To view or restore from a backup: open Settings > View Auto-Backups or Restore from Backup.


## Recovering from a Problem

App does not start:
- Confirm .NET Framework 4.8 is installed (see above).
- Check %APPDATA%\PizzaExpress\Logs\ for a crash log.

Settings or prices look wrong:
- Open Settings and verify values. Prices can be reset by clearing the field and saving;
  the app will use built-in defaults if the stored value is missing.

Orders missing after moving the EXE:
- The database is in %APPDATA%\PizzaExpress\orders.db, not next to the EXE.
  Copy the EXE to the new location; your data stays where it is.

Need to move data to a new machine:
- Copy %APPDATA%\PizzaExpress\orders.db to the same path on the new machine.
  The app will pick it up automatically on the next launch.
```

- [ ] **Step 4.2: Verify FIRST-RUN.md is ASCII-only**

```powershell
$bytes = [System.IO.File]::ReadAllBytes("FIRST-RUN.md")
$nonAscii = $bytes | Where-Object { $_ -gt 127 }
Write-Host "Non-ASCII bytes in FIRST-RUN.md: $($nonAscii.Count)"
```

Expected: `Non-ASCII bytes in FIRST-RUN.md: 0`

- [ ] **Step 4.3: Add first-run guide reference to Package-PortableRelease.ps1**

File: `scripts/Package-PortableRelease.ps1`

In the `$portableReadme` here-string, locate the "Local data" block ending with the
`Backups` line, and the blank line that follows before "Verifying this download".

Current content (lines ~75-80):
```
Local data (created automatically - never stored inside this folder)
  Database : %APPDATA%\PizzaExpress\orders.db
  Logs     : %APPDATA%\PizzaExpress\Logs\
  Backups  : %APPDATA%\PizzaExpress\Backups\

Verifying this download
```

Use Edit tool. Add the new line after the Backups line:

old_string:
```
  Backups  : %APPDATA%\PizzaExpress\Backups\

Verifying this download
```

new_string:
```
  Backups  : %APPDATA%\PizzaExpress\Backups\
First-run guide : See FIRST-RUN.md in the GitHub repository for setup and recovery steps.

Verifying this download
```

- [ ] **Step 4.4: Verify the script is still ASCII-only**

```powershell
$bytes = [System.IO.File]::ReadAllBytes("scripts\Package-PortableRelease.ps1")
$nonAscii = $bytes | Where-Object { $_ -gt 127 }
Write-Host "Non-ASCII bytes in Package-PortableRelease.ps1: $($nonAscii.Count)"
```

Expected: `Non-ASCII bytes in Package-PortableRelease.ps1: 0`

- [ ] **Step 4.5: Run tests to confirm count is still 527**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 527/527 passed.

- [ ] **Step 4.6: Commit**

```powershell
git add FIRST-RUN.md scripts/Package-PortableRelease.ps1
git commit -m "docs: add FIRST-RUN.md first-launch guide; reference it from portable README"
```

---

### Task 5: Version bump, CHANGELOG, release validation, tag, push

**Files:**
- Modify: `WindowsFormsApplication3/Properties/AssemblyInfo.cs`
- Modify: `CHANGELOG.md`

Test count after this task: 527 (no change).

- [ ] **Step 5.1: Bump version in AssemblyInfo.cs**

File: `WindowsFormsApplication3/Properties/AssemblyInfo.cs`

Current lines 35-36:
```csharp
[assembly: AssemblyVersion("2.65.0.0")]
[assembly: AssemblyFileVersion("2.65.0.0")]
```

Use Edit tool to replace both lines:
```csharp
[assembly: AssemblyVersion("2.66.0.0")]
[assembly: AssemblyFileVersion("2.66.0.0")]
```

- [ ] **Step 5.2: Prepend v2.66.0 entry to CHANGELOG.md**

File: `CHANGELOG.md`

After the `# Changelog` header and format line and `---`, and before the existing
`## [Unreleased]` section, prepend this entry (all ASCII):

```markdown
## [v2.66.0] - 2026-05-22

### Fixed
- Encoding corruption (mojibake) in compiled user-facing text caused by UTF-8-without-BOM
  source files being read as Windows-1252 by the .NET Framework compiler:
  - Program.cs: crash dialog title now renders as "Pizza Express - Unexpected Error"
  - SettingsForm.cs: settings window title now renders as "Pizza Express - Settings"
  - OrderHistoryForm.cs: sort arrows now render as ^ / v instead of corrupted sequences
  - AppConfig.cs: Manawatu-Whanganui region name now renders correctly via C# Unicode escape

### Added
- FIRST-RUN.md: end-user first-launch guide covering .NET 4.8 requirement, data paths,
  defaults, PIN setup, auto-backup, and recovery steps
- StartupReadinessTests: integrated test pinning the fresh-directory startup chain
  (DatabaseMigrator -> settings seed -> CartService defaults -> PIN bypass -> auto-backup)
  527 total tests
- Portable README now references FIRST-RUN.md

### Changed
- README, CLAUDE.md, PROJECT_HANDOFF.md updated to v2.65.0 / 526 tests / 96.9% coverage

---

```

Place this block immediately after the `---` separator that follows the `# Changelog` header,
so it becomes the first versioned entry in the file.

- [ ] **Step 5.3: Debug build and test -- expect 527/527**

```powershell
dotnet restore WindowsFormsApplication3.sln
dotnet build WindowsFormsApplication3.sln --configuration Debug
.\scripts\Run-Tests.ps1 -Configuration Debug
```

Expected: 527/527 passed.

- [ ] **Step 5.4: Release build and test -- expect 527/527**

```powershell
dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
```

Expected: 527/527 passed.

- [ ] **Step 5.5: Coverage gate**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
```

Expected: gate pass (threshold 75%, current actual ~96.9%).

- [ ] **Step 5.6: Package and smoke test**

```powershell
.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
```

Expected: smoke pass. PORTABLE-README.txt in the ZIP must contain the first-run guide line:
`First-run guide : See FIRST-RUN.md in the GitHub repository for setup and recovery steps.`

Inspect it to confirm:
```powershell
$zip = Get-Item .\artifacts\PizzaExpress-*-portable.zip | Select-Object -First 1
Add-Type -Assembly System.IO.Compression.FileSystem
$arch = [System.IO.Compression.ZipFile]::OpenRead($zip.FullName)
$entry = $arch.Entries | Where-Object { $_.Name -eq "PORTABLE-README.txt" } | Select-Object -First 1
$reader = New-Object System.IO.StreamReader($entry.Open())
$content = $reader.ReadToEnd()
$reader.Close(); $arch.Dispose()
Write-Host $content
```

- [ ] **Step 5.7: Update CLAUDE.md and PROJECT_HANDOFF.md to v2.66.0**

Update CLAUDE.md "Current Verified Handoff":
```
- Current working version: `v2.66.0`. CI-verified green (run [fill in after push]): 527/527 tests.
```

Update PROJECT_HANDOFF.md "Latest Verified State":
```
- Current `master` / `origin/master`: `v2.66.0`
- Pre-push validation: Debug 527/527 passed, Release 527/527 passed, coverage gate passed, portable package smoke passed.
```

Update README.md badges (line 4-5):
```
![Version](https://img.shields.io/badge/version-2.66.0-brightgreen)
![Tests](https://img.shields.io/badge/tests-527%20passing-success)
```

- [ ] **Step 5.8: Commit, tag, push**

```powershell
git add WindowsFormsApplication3/Properties/AssemblyInfo.cs `
        CHANGELOG.md `
        README.md `
        CLAUDE.md `
        PROJECT_HANDOFF.md
git commit -m "v2.66.0: fix encoding corruption, add FIRST-RUN.md, startup readiness test"
git tag v2.66.0
git push origin master
git push origin v2.66.0
```

Expected: CI workflow triggers. Monitor via:

```powershell
gh run list --workflow=build-and-test.yml --limit 3
```

Wait for green, then verify release assets:

```powershell
gh release view v2.66.0
```

Expected: ZIP and .sha256 assets present.

- [ ] **Step 5.9: Update CLAUDE.md and PROJECT_HANDOFF.md with confirmed CI run IDs**

After CI run IDs are known, fill in the placeholders from Step 5.7 with the actual run
numbers. Commit:

```powershell
git add CLAUDE.md PROJECT_HANDOFF.md
git commit -m "docs: record v2.66.0 CI run IDs"
git push origin master
```

---

## Guardrails

- Do NOT add a UTF-8 BOM to any source file.
- Do NOT fix comment decorators in files not edited for string-literal reasons.
- Do NOT add non-ASCII characters to PowerShell scripts or YAML files.
- FIRST-RUN.md must remain ASCII-only (straight apostrophes, no curly quotes, no em dashes).
- Do NOT include Co-Authored-By trailers in git commit messages.
- Test count: 526 after Tasks 1-2, 527 from Task 3 onwards.
- When writing the C# escape for AppConfig.cs using the Edit tool: use `\\u016B` in the
  JSON parameter, not U+016B (the actual character) -- the JSON layer converts the latter to the actual character,
  defeating the fix. Verify the file contains the literal six ASCII bytes for the escape.
