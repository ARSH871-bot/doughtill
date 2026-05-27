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
