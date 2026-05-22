# v2.66.0 First-Run Readiness Design Spec

**Date:** 2026-05-22
**Target version:** v2.66.0
**Status:** Draft - awaiting review

---

## Goal

Ship a trustworthy first-run experience:

1. Fix confirmed encoding corruption that produces mojibake in compiled user-facing text.
2. Update stale repo-truth documentation to the current verified release.
3. Add an integrated first-run readiness test that pins the fresh-directory startup chain.
4. Deliver a FIRST-RUN.md guide that answers the five questions a new user has in the first five minutes.

---

## Root Cause: Encoding Corruption

**Confirmed:** The four affected .cs files are UTF-8 encoded **without BOM**:

| File | Non-ASCII bytes |
|------|----------------|
| WindowsFormsApplication3/Program.cs | 282 |
| WindowsFormsApplication3/Config/AppConfig.cs | 1088 |
| WindowsFormsApplication3/Forms/SettingsForm.cs | 1665 |
| WindowsFormsApplication3/OrderHistoryForm.cs | 2289 |

The .NET Framework csc.exe compiler reads UTF-8-without-BOM source files using the system default code page (Windows-1252 on English Windows). Non-ASCII characters in **string literals** compile as the Windows-1252 misinterpretation of their UTF-8 bytes, producing mojibake in the running binary.

Comments are not compiled into the binary and do not affect runtime behavior. However, the same files contain comment decorators using box-drawing characters that appear as mojibake when source is read with a Windows-1252 tool. These are cleaned up in the same commits for consistency.

---

## Encoding Fix Rules

| Category | Character | Replacement |
|----------|-----------|-------------|
| Dialog title separator | em dash U+2014 | ` - ` (ASCII space-dash-space) |
| Sort arrow ascending | U+25B2 | `^` (caret, ASCII) |
| Sort arrow descending | U+25BC | `v` (lowercase v, ASCII) |
| NZ region macron | u in Manawatu-Whanganui (U+016B) | C# Unicode escape (see Task 2) |
| Comment box-drawing | U+2500 and variants | `--` or `-` (ASCII dashes) |
| PowerShell scripts | n/a | no changes - already ASCII, constraint preserved |
| YAML files | n/a | no changes - already ASCII, constraint preserved |

---

## Scope

### Task 1: Repo-truth update

**Files:**
- `README.md` -- badges stale at v2.62.0 / 498 tests
- `CLAUDE.md` -- references v2.63.0 / 508 tests
- `PROJECT_HANDOFF.md` -- behind on current verified state

**Changes to README.md:**
```
line 4:  version-2.62.0  ->  version-2.65.0
line 5:  tests-498%20passing  ->  tests-526%20passing
```

**Changes to CLAUDE.md** -- "Current Verified Handoff" section:
```
version:   v2.65.0
tests:     526/526
coverage:  96.9%
build run: 26267480166
release run: 26267480996
```
Update the validation command expected count from 508 to 526.
Replace any em dash or non-ASCII characters while editing.

**Changes to PROJECT_HANDOFF.md** -- update to current verified state:
```
version:   v2.65.0
tests:     526/526
CI build/test run: 26267480166 (passed)
CI release run:    26267480996 (passed, ZIP + sha256 published)
release URL: https://github.com/ARSH871-bot/pizza-ordering-system/releases/tag/v2.65.0
commit: 0ba8cd44a4aef93927cff1cb6bcef4a300364877
```
Replace any em dash or non-ASCII characters while editing.

No code changes, no test changes. Test count stays at 526.

---

### Task 2: Encoding fix -- user-facing string literals

**Files:**
- `WindowsFormsApplication3/Program.cs`
- `WindowsFormsApplication3/Forms/SettingsForm.cs`
- `WindowsFormsApplication3/OrderHistoryForm.cs`
- `WindowsFormsApplication3/Config/AppConfig.cs`

**Before editing each file:** search for any tests in `PizzaExpress.Tests/` that assert on the
current string values. Run `grep` for `Pizza Express`, sort arrows, and `Manawat` in the test
project and update those assertions to match the new strings before or alongside the source change.

---

**Program.cs line 66** -- dialog title for crash handler:

Change the string argument to `MessageBox.Show` from:
```
"Pizza Express [em dash] Unexpected Error"
```
to:
```csharp
"Pizza Express - Unexpected Error"
```
(Replace the em dash character U+2014 with ` - `, ASCII space-dash-space.)

---

**SettingsForm.cs line 49** -- form title in constructor:

Change:
```csharp
Text = "Pizza Express - Settings";
```
(Replace the em dash character U+2014 in the current source with ` - `, ASCII space-dash-space.)

The result:
```csharp
Text = "Pizza Express - Settings";
```

---

**OrderHistoryForm.cs** -- column header and sort arrows:

Line 210 (initial column header):
```csharp
// Before (triangle U+25BC in initial header):
_listView.Columns.Add("Date / Time [down triangle]",  150);

// After:
_listView.Columns.Add("Date / Time v",  150);
```

Lines 298-301 (sort arrow replace/append):
```csharp
// After:
string baseName = _listView.Columns[i].Text
    .Replace(" ^", string.Empty)
    .Replace(" v", string.Empty);
_listView.Columns[i].Text = i == _sortColumn
    ? baseName + (_sortAscending ? " ^" : " v")
    : baseName;
```
(Replace triangle characters U+25B2/U+25BC with `^` and `v` in both the strip-and-append
logic and the initial header value above.)

---

**AppConfig.cs line 49** -- NZ region list:

The current source contains `"Manawatu-Whanganui"` where the u has a macron (U+016B).
Without BOM, the compiler reads this as mojibake.

The fix uses a C# Unicode escape, which is encoding-independent. Replace the u-with-macron
character (U+016B) in the source file with the six ASCII characters that form the C# escape:
backslash, lowercase-u, 0, 1, 6, B -- written immediately after "Manawat" with no spaces.

In the source file the string literal must read:

```
"Manawatu-Whanganui"
```

where the u is the escape sequence written as: backslash, lowercase u, zero, one, six,
uppercase B -- in sequence with no spaces -- giving the six ASCII characters that form the
C# escape. Either form is acceptable; the concatenation form is easier to verify in the spec
since it avoids any encoding ambiguity.

---

**Comment decorators in the same four files:**

While these files are open for the string fixes above, also replace all occurrences of the
box-drawing comment decorators. The pattern is:

```
// -- (using U+2500 box-drawing characters)
```

Replace with plain ASCII:

```
// -- (using ASCII dashes)
```

Do not modify comment decorators in files not already being changed for string-literal reasons.

---

**Test count after Task 2:** 526/526. This is a pure string-content change with no logic change.

---

### Task 3: First-run readiness test

**File:**
- Create: `PizzaExpress.Tests/Tests/StartupReadinessTests.cs`

**What it pins:** The full pre-UI startup chain against a fresh directory with no database.
This is the contract the codebase makes to a first-time user.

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

**Class attributes:** `[TestClass]` only. No `[DoNotParallelize]` -- no WinForms, no STA,
pure infrastructure test.

**Test count after Task 3:** 527 (526 + 1).

---

### Task 4: FIRST-RUN.md and portable README update

**Files:**
- Create: `FIRST-RUN.md` (repo root)
- Modify: `scripts/Package-PortableRelease.ps1` (add one reference line in PORTABLE-README content)

**FIRST-RUN.md must be ASCII-only throughout** (straight apostrophes, no curly quotes, no
em dashes, no Unicode). The portable README script is a .ps1 file -- the ASCII constraint
on PowerShell scripts applies; the generated README must also stay ASCII.

**FIRST-RUN.md content:**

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

**Package-PortableRelease.ps1 change:**

In the `$portableReadme` here-string, after the "Local data" block and before
"Verifying this download", add one plain-ASCII line:

```
First-run guide : See FIRST-RUN.md in the GitHub repository for setup and recovery steps.
```

The complete PORTABLE-README.txt content must remain ASCII. No Unicode characters in the
script or in the README it generates.

---

### Task 5: CHANGELOG entry, version bump, release validation, tag, push

**Files:**
- `WindowsFormsApplication3/Properties/AssemblyInfo.cs`: bump 2.65.0.0 to 2.66.0.0
- `CHANGELOG.md`: add v2.66.0 entry (ASCII only)

**CHANGELOG entry to prepend after the `# Changelog` header:**

```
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
```

**Validation sequence:**

```powershell
.\scripts\Run-Tests.ps1 -Configuration Debug
# expect 527/527

dotnet build WindowsFormsApplication3.sln --configuration Release --no-restore -v minimal
.\scripts\Run-Tests.ps1 -Configuration Release
# expect 527/527

.\scripts\Run-Tests.ps1 -Configuration Debug -ResultsDirectory ".\TestResults" -LogFileName "results.trx" -CollectCoverage -CoverageOutput ".\TestResults\coverage.xml"
.\scripts\Check-Coverage.ps1 -CoverageXml ".\TestResults\coverage.xml" -PackageFilter "WindowsFormsApplication3" -MinLineRate 0.75
# expect gate pass (threshold 75%)

.\scripts\Package-PortableRelease.ps1 -Configuration Release
.\scripts\Test-PortablePackage.ps1 -PackagePath .\artifacts\PizzaExpress-*-portable.zip
# expect smoke pass

git add ...
git commit -m "v2.66.0: fix encoding corruption, add FIRST-RUN.md, startup readiness test"
git tag v2.66.0
git push origin master && git push origin v2.66.0
```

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

## Non-Goals and Guardrails

- Do not add UTF-8 BOM to source files -- the targeted ASCII/escape approach is safer.
- Do not fix comment decorators in files not already being modified for string-literal reasons.
- Do not add non-ASCII characters to PowerShell scripts or YAML files.
- Do not create an installer in this version -- portable ZIP is the stable baseline.
- Do not add Co-Authored-By trailers to commits.
- FIRST-RUN.md must be ASCII-only throughout (straight apostrophes, no Unicode).
- The PORTABLE-README addition must be a single plain-ASCII line in the here-string.
- Test count: 526 after Tasks 1-2, 527 from Task 3 onwards.
