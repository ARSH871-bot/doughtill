# Product Demo Video - Session Prompt

You are a fresh Claude Code session in the Pizza Express NZ POS repo (C# 7.3 WinForms, .NET Framework 4.8,
SQLite + Dapper, MSTest). Your job: produce a polished, narrated demo video of the whole product, presented
by the owner, **Arsh**, that the owner can show people instead of demonstrating by hand. Record the real app
driven by a script, and make the scripted run also check the product, so the video is a recorded end-to-end
validation. The owner made the decisions below; do not re-ask them. Stop only where this prompt says to.

## 0. Gate: only record a stable product

State when this prompt was written (2026-12-08): v2.82.0 screen fit is finished on branch
`feat/v2.82-screen-fit`, commit `0cec200` (last code change `3d34bf9`). `scripts/Validate-Release.ps1`
passed on it: Debug and Release builds clean with `-warnaserror`, 867/867 tests in both, coverage 96.6%
(75% gate), portable package smoke test passed; summary in `TestResults/validate-v2.82/summary.txt`.
v2.81.0 and v2.82.0 were still local and unpushed. Shipping them is the owner's call and does not block
recording.

1. `git status --short`, `git branch --show-current`, `git log --oneline -5`.
2. Confirm every task in `docs/superpowers/plans/2026-12-08-v2.82-screen-fit.md` is ticked.
3. If any production or test code changed since `3d34bf9`, or `summary.txt` is missing or not all PASS,
   run `.\scripts\Validate-Release.ps1` once in the background (about 20 minutes; logs per step) and
   continue only if every step passes. If it fails: STOP, report the failing step and its log tail, and
   record nothing.
4. Record from that validated commit (tagged or not). Read the version from the assembly; the video
   shows that version and uses the measured test and coverage numbers.

## 1. Context budget rules (sessions in this repo have died from "Prompt is too long")

- Never read whole large files (`Form1.cs`, `Form1.Designer.cs`, big tests): Grep -n, then Read <= 80 lines.
- Every build, test, recording and ffmpeg command writes to a log; look only at the tail (<= 15 lines).
- Images are expensive. Never view raw video frames one by one. Check the video with contact sheets: one
  PNG of 4x4 frames made by ffmpeg (`fps=1/N,scale=480:-1,tile=4x4`). At most 5 images in the session.
- Use `superpowers:subagent-driven-development` with `sonnet` subagents, one at a time, each replying in
  <= 15 lines with full detail in a report file. `opus` only if sonnet fails a task twice.
- Never run the test suite while a recording runs (`DialogAutoCloser` closes dialogs across the desktop).
- Checkpoint after each task: local commit (code/docs only, never the video), one line in a ledger.
- Past ~60 tool calls: finish the current task, write a 15-line "Resume here" at the top of the plan file,
  and tell the owner to resume with `Resume docs/superpowers/plans/<plan file>`.

## 2. Decisions (made - implement, don't re-litigate)

- D1 Name: "Arsh" appears on the title card ("Presented by Arsh"), in the narration (first person, as
  Arsh), on the closing card ("Thank you - Arsh"), and as the customer on the main demo order, so it shows
  on the receipt, in Order History and in the search. The app has one shared staff PIN, not named staff
  logins: do not invent a staff-name feature. Use no other personal details of the owner.
- D2 Never touch real shop data. `Program.DefaultDataDirectory()` (Program.cs ~93) always uses
  `%APPDATA%\PizzaExpress`. `Environment.GetFolderPath` ignores environment variables, so add a small,
  tested override: environment variable `PIZZAEXPRESS_DATA_DIR`. When it is set to a non-empty path, every
  data location (database, backups, logs) goes there. Grep every `SpecialFolder.ApplicationData` use
  (Program.cs, `FileLogger.cs`, the About text in `Form1.cs` ~632) and route each through one method.
  Write unit tests first. Add an "Unreleased" CHANGELOG entry; no version bump. This is the only product
  change allowed; it also gives the owner a training/demo mode.
- D3 Safety guard: before and after every run, record the size and last-write time of the real
  `%APPDATA%\PizzaExpress\orders.db` (if it exists). If it changed, stop, tell the owner, and do not reuse
  the video. Demo data folder: `C:\PizzaExpressDemo\data` if creatable without admin rights, otherwise
  `%LOCALAPPDATA%\PizzaExpressDemo\data`. Delete and re-create it at the start of every run, so runs repeat.
- D4 Tools, all free and offline: ffmpeg (screen capture with `gdigrab`, editing, encoding); .NET Framework
  UI Automation (`System.Windows.Automation`, no NuGet) to drive the app; `SendInput` for visible mouse
  moves, clicks and typing; `System.Speech` for narration (installed voices: Microsoft Zira and David,
  en-US). ffmpeg is not installed. The owner approves installing it with
  `winget install --id Gyan.FFmpeg -e --scope user` (winget checks hashes). If that fails, stop and ask.
  Nothing is uploaded anywhere.
- D5 Code layout: `tools/DemoDriver/` (SDK-style net48 console project, NOT in WindowsFormsApplication3.sln,
  so CI, tests and coverage stay unchanged); `scripts/Record-Demo.ps1` (ASCII only) runs everything with one
  command; `docs/demo/storyboard.md` is the single source for scenes, captions, narration lines and expected
  values. Output goes to `artifacts/demo/<yyyyMMdd-HHmm>/` (already git-ignored).
- D6 Find controls by AutomationId. WinForms sets it to the control's Name, and the Names are stable (the
  tests rely on them). Find code-built buttons without a Name by their text.
- D7 Narration drives timing: render each narration line to WAV first and measure its length. The driver
  waits for at least that long before the next action, so voice and screen stay in sync. Captions come
  from the same lines.
- D8 Video format: 1920x1080, 30 fps, H.264 (yuv420p, CRF ~20) + AAC, 5-7 minutes. Canvas: the recorded app
  scaled to fit above a dark caption band about 120 px tall, so captions never cover the app's action bar.
  Deliver: `PizzaExpress-v<version>-demo-Arsh.mp4` (narrated + captions), `...-silent.mp4` (captions, no
  voice), `.srt`, `chapters.txt` (YouTube-style timestamps), `narration-script.md` (lines with timestamps,
  so the owner can re-record the voice in their own voice), `contact-sheet.png`, and the driver log.
- D9 Recording area: the primary monitor's work area (the app is maximized; the taskbar stays out of the
  shot). Modal dialogs open centred on the app, so they are captured too. The driver shows its own plain,
  borderless, full-work-area "stage" window in the brand colour behind the app, so no desktop, icons or
  wallpaper ever show (also during the window-resize scene). The cursor is captured (`-draw_mouse 1`).
- D10 Privacy and honesty: all demo data obviously fictional (customer phones like `021 000 0001`,
  addresses like `12 Example Street, Auckland`, GST number `000-000-000`, shop address with "DEMO" in it).
  No screen in the video may show a file path (it contains the Windows username): avoid them or choose the
  demo folder so it has none. Show no printing, clipboard or file dialogs; receipt print preview is fine.
  The About box shows the data folder, so leave it out. Click Exit only to end the recording.
  Numbers in the video (tests, coverage) must be measured in this session. Show only features that exist.

## 3. Storyboard (verify each feature against README, CHANGELOG, USER_STORIES and the UI before scripting)

Unrecorded seed pass: launch the app with the demo folder (no PIN set means no login). In Settings: set the
shop details (D10), a demo PIN, a cash float. Then place 6-8 varied earlier orders (pickup and delivery,
cash and non-cash with a reference, one promo, one voided with a reason). Fast, no narration.

Recorded pass (target times; narration as Arsh, first person, friendly, plain English):

| # | Scene | Shows |
|---|---|---|
| 0 | Title card (5 s) | "Pizza Express NZ POS", "Presented by Arsh", version, "Demo data" |
| 1 | Start (20 s) | launch, PIN login, maximized window that fits the screen, crisp text |
| 2 | Build an order (60 s) | size, crust, toppings, quantity; Add Pizza to Cart; a second, different pizza; drinks; a side; status bar ("Cart is empty - current pizza $X", then cart lines) and live total |
| 3 | Review the cart (60 s) | Confirm Order; right-click quantity up/down, duplicate, line notes (chip + free text), Edit pizza... changes the size; totals update |
| 4 | Checkout (60 s) | customer "Arsh", delivery with fee, promo code discount, cash payment with change, Submit; receipt preview with shop header and Order ID |
| 5 | Order history (45 s) | search "Arsh", reprint receipt, void a seed order with a reason (PIN asked again), status shown |
| 6 | Reports (45 s) | Sales Report with GST; End of Day cash-up (float, counted cash, over/short), Z-report preview |
| 7 | Settings (30 s) | shop details that head every receipt, prices, backup status (no paths) |
| 8 | Fits every screen (30 s) | restore and resize the window down to its minimum size (1000x640 logical): cards wrap and scroll, action bar and header toolbar stay visible; maximize again |
| 9 | Built to be trusted (15 s card) | measured test count and coverage, CI on every change, data stays on the shop PC, PINs hashed, zero-cost stack |
| 10 | Closing card (5 s) | "Thank you - Arsh", version |

The validation inside the demo: before scripting, compute the main order's expected amounts from the
seeded prices and promo rules and write them into the storyboard. The driver asserts them wherever the UI
exposes text: live total -> review totals -> payment total and change -> Order History row -> Sales Report
includes it. This is the repo's end-to-end money chain. On any failed check, timeout or unexpected dialog,
stop the recording, keep the logs, and report. List checks the UI could not expose (for example the print
preview image).

## 4. Tasks

1. Gate (section 0), then write a plan `docs/superpowers/plans/2026-12-08-demo-video.md` with checkboxes,
   and the storyboard `docs/demo/storyboard.md`. Commit both.
2. D2 data-folder override with tests first; full suite green; commit.
3. Install ffmpeg (D4). Prove capture works with a 5-second test clip of the stage window, and view one
   contact sheet.
4. DemoDriver: launch the Release exe with `PIZZAEXPRESS_DATA_DIR` set; seed pass; recorded pass;
   narration WAVs and timing (D7); assertions; a timeline JSON (scene and caption start/end times relative
   to the recording start); abort if the cursor is not where the driver left it (someone touched the
   mouse) or if the app loses the foreground. Develop it with dry runs: no recording, fast pacing, no voice.
5. `Record-Demo.ps1`: build Release, guard (D3), fresh demo folder, start ffmpeg, run the driver, stop
   ffmpeg cleanly (send `q`, never kill it), then build the final videos from the timeline: title and
   closing cards (ffmpeg `drawtext` on the brand colour), caption band, narration mixed at its timestamps,
   SRT, chapters, contact sheet. Switches: `-DryRun`, `-NoVoice`.
6. Real recording, then the owner prep below.

## 5. Recording with the owner

The recording takes over the mouse and keyboard. Before the real run, tell the owner in <= 6 lines: turn
on Do Not Disturb, close anything that may pop up, do not touch the mouse or keyboard for about N minutes
(N measured from the dry run), and keep the screen at its usual 1920x1200, 125% scaling. Then ask once:
"Ready to record?" and wait. If a run aborts, fix the cause and re-run the whole thing; each run starts
from a fresh demo folder, so runs repeat.

## 6. Check the video before you call it done

- `ffprobe`: 1920x1080, 30 fps, H.264 + AAC (the silent file: no audio), duration 5-7 minutes.
- Two contact sheets (narrated video, first and second half): every scene present, captions inside the
  band, no desktop, taskbar, notifications, file paths or error dialogs, text readable.
- The driver log shows every assertion passed and the D3 guard reports the real database untouched.
- SRT and chapters match the timeline.
- You cannot hear: list "Arsh" pronunciation and voice quality as owner checks.

## 7. Done means

All deliverables from D8 exist in `artifacts/demo/<timestamp>/` and pass section 6. Tests are green and the
D2 change is committed locally with tests. Then tell the owner briefly: the absolute path of the narrated
video, its length, what it shows, what the run proved (assertions passed, real data untouched), what you
could not check (voice, pronunciation), and how to re-record later with one command. Ask whether to commit
the tooling to a branch for the next release. Never push, merge, tag or upload anything without the owner's
explicit OK.

## 8. Repo rules that still apply

- Read CLAUDE.md (auto-loaded) and the guardrail sections of AGENTS.md. Do not rewrite the stack; keep
  business logic out of UI code; no money/cart/checkout/persistence/receipt behaviour changes.
- Toolchain: `$env:DOTNET_ROOT="$env:LOCALAPPDATA\Microsoft\dotnet"; $env:PATH="$env:DOTNET_ROOT;$env:PATH"`;
  tests: `.\scripts\Run-Tests.ps1 -Configuration Debug -VsTestPath "$env:LOCALAPPDATA\PizzaExpressDevTools\testplatform\tools\net462\Common7\IDE\Extensions\TestPlatform\vstest.console.exe"`;
  full validation: `.\scripts\Validate-Release.ps1` (finds the toolchain itself; writes per-step logs and a summary).
- Find controls by their designer Names; the main window's layout is built in `Form1.Layout.cs`. In the
  Make Payment tab, Enter in the promo box applies the code (it does not press Pay).
- No non-ASCII characters in .ps1/.yml files. No Co-Authored-By trailer in commit messages.
- Local commits only; push, PR, merge, tag and any upload need the owner's explicit OK.
