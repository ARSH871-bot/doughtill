# Demo Video Implementation Plan

## Resume here (2026-12-09)

0. Update (2026-12-09, session 2): Task 6 is done (`62ee3f2`, `0fc005f`). Validate-Release passed all 8 steps, 875/875, coverage 96.6%
   (`TestResults/validate-20261209-014446`). The final opus review's Critical (the stage did not hide other windows; the rehearsal
   media shows the owner's email) and its two Important items were fixed in `a3c6289` and re-reviewed clean. Next: owner prep, then
   "Ready to record?" with the voice choice, then `scripts\Record-Demo.ps1 -Voice <name>` in the background (it runs longer than
   10 min), then the spec section 6 checks. Ask the owner whether to delete `artifacts/demo/rehearsal-20261209-0100` (it holds the email).
   DONE 2026-12-09: real recording `artifacts/demo/20261209-0902` (voice David), RUN GOOD, 7:40, 105 PASS, real DB untouched,
   section 6 checks pass. Open owner decisions: delete the old test folders under `artifacts/demo/` (the auto-mode check blocked a
   bulk delete), and what to do with this branch (merge into `feat/v2.82-screen-fit`, PR, or keep).
   The ledger has everything; the items below are the session 1 state.
1. Tasks 1-5 are complete and reviewed on branch `feat/demo-video` (commits `72384ac..d6ed2a3`); Task 3 (ffmpeg 9.1) is done.
2. Read the SDD ledger first: `.superpowers/sdd/2026-12-08-demo-video/progress.md` (rulings R1-R13, deferred minors, the real-DB baseline).
3. The driver's command line, the `timeline.json` shape and the pacing evidence are in `.superpowers/sdd/2026-12-08-demo-video/task-5-report.md`.
4. Rehearsal capture for building the compose step without taking over the desktop: `artifacts/demo/rehearsal-20261209-0100`.
   - It holds `raw.mkv` (1920x1140, yuv444p, 1.9% dropped frames), `timeline.json` and the narration WAVs.
   - Capture stops after scene 8 (`captureEnd`); cards 0, 9 and 10 are composed from the timeline.
5. Next is Task 6. Run `bash <sdd skill>/scripts/task-brief <this plan> 6`, then dispatch one fresh sonnet implementer with:
   - the brief path, task-5-report.md and the rehearsal folder;
   - the instruction to develop and verify with `-ComposeOnly` on the rehearsal;
   - then a task review.
6. Then Task 7:
   - Run `Validate-Release.ps1` in the background, with no driver runs meanwhile; its numbers go on the trust card.
   - One opus whole-branch review.
   - Owner prep (<= 6 lines), then ask once "Ready to record?" together with the TTS voice choice (Zira or David, ruling R5).
   - The real run needs about 9.2 minutes hands off.
   - Then the spec section 6 checks and the report to the owner.
7. Owner decisions this session:
   - Cover the whole product at a natural pace (Pacing constraint).
   - Do not trim for length ("let it be 7:06"). The rehearsal is 7:34 because of the enforced 1.2 s holds; the owner was told and offered tightening. Accept up to 7:45 (R13).
8. Context rule: this session stopped at about 70 tool calls by the spec's budget rule. Keep the controller lean: subagent reports go to files, and you read only tails.

> For agentic workers: executed with superpowers:subagent-driven-development (one sonnet subagent at a time).
> Steps use checkbox (`- [ ]`) syntax.

**Spec (binding):** `docs/superpowers/prompts/2026-12-08-demo-video-prompt.md` - owner decisions D1-D10 are final.

**Goal:** one command, `scripts/Record-Demo.ps1`, records a narrated, captioned 5-7 minute demo of the real
app (presented by Arsh), driven by UI Automation, and asserts the money chain while it records, so the video
is also an end-to-end validation.

**Branch:** `feat/demo-video`, stacked on `feat/v2.82-screen-fit` (`5f986bb`). Local commits only.

## Global Constraints

- C# 7.3, .NET Framework 4.8. UI Automation uses the framework assemblies `UIAutomationClient` and
  `UIAutomationTypes`; narration uses the framework assembly `System.Speech`. No new NuGet packages in the
  product or test projects.
- `tools/DemoDriver/` is an SDK-style `net48` console exe and is NOT added to `WindowsFormsApplication3.sln`
  (CI, tests and coverage stay unchanged).
- The only product change is the `PIZZAEXPRESS_DATA_DIR` override (Task 2). No money, cart, checkout,
  persistence or receipt behaviour changes.
- Never touch real shop data. Real DB: `%APPDATA%\PizzaExpress\orders.db`. Demo data folder:
  `C:\PizzaExpressDemo\data` if creatable without admin rights, else `%LOCALAPPDATA%\PizzaExpressDemo\data`;
  deleted and re-created at the start of every run. Guard: record size + last-write time of the real DB
  before and after every run; if it changed, abort and say so.
- Demo data obviously fictional: phones `021 000 0001`.., addresses `12 Example Street, Auckland`.., GST
  number `000-000-000`, shop address containing `DEMO`. The main demo order's customer is `Arsh`. No other
  personal details of the owner. The app has one shared staff PIN; do not invent named staff logins.
- No frame of the video may show a file path, printing, the clipboard, a file dialog or the About box.
  Receipt print preview is fine. Exit is clicked only to end the recording.
- Find controls by AutomationId (= the WinForms control Name); code-built buttons without a Name by text.
- The driver process must be DPI aware (the owner's screen is 1920x1200 at 125%), so UIA bounding
  rectangles, `SendInput` coordinates and ffmpeg `gdigrab` coordinates are all physical pixels.
- Video: 1920x1080, 30 fps, H.264 yuv420p CRF ~20 + AAC, 5-7.5 minutes (owner accepted 7:06 on 2026-12-09). The recorded app is scaled to fit
  above a dark caption band about 120 px tall; captions never cover the app.
- Output: `artifacts/demo/<yyyyMMdd-HHmm>/` (git-ignored). Never commit video, audio or images.
- Pacing (owner request 2026-12-08: cover the whole product at a natural speed, neither rushed nor slow).
  The final video plays at real time: no speed-up or slow-down in post (no `setpts`/`atempo` on the app
  footage). Full-pace defaults, all in one `Pacing` settings class so they can be tuned in one place:
  TTS rate -1 (calm, clear; `--rate` overrides); mouse moves eased over 0.35-0.8 s by distance, then
  ~0.15 s hover before a click; typing ~70 ms per character (names and short fields), never paste text;
  after every visible result (a total changes, a dialog or tab opens, a row appears) hold >= 1.2 s before
  the next action so a viewer can read it; 0.4-0.6 s gap after each narration line; no dead air longer
  than 2.5 s (no narration and no motion). Every storyboard scene appears; each scene's recorded length
  stays within +-30% of its target (5,20,60,60,60,45,45,30,30,15,5 s) and the whole video within 5-7.5 min (owner accepted 7:06 on 2026-12-09).
  The driver writes a pacing summary to `driver.log` at the end (per-scene actual vs target, longest dead
  air); the compose step refuses to call a run good if a scene is out of range, and says which.
- No non-ASCII characters in `.ps1`/`.yml` files. No `Co-Authored-By` trailer in commit messages. Never
  push, tag, merge or upload.
- Every build, test, recording and ffmpeg command writes to a log file; inspect only its tail (<= 15 lines).
- Never run the test suite while the driver runs (`DialogAutoCloser` closes dialogs desktop-wide), and never
  two WinForms test processes at once.
- Toolchain (no Visual Studio on this PC):
  `$env:DOTNET_ROOT="$env:LOCALAPPDATA\Microsoft\dotnet"; $env:PATH="$env:DOTNET_ROOT;$env:PATH"`.
  Tests: `.\scripts\Run-Tests.ps1 -Configuration Debug -VsTestPath "$env:LOCALAPPDATA\PizzaExpressDevTools\testplatform\tools\net462\Common7\IDE\Extensions\TestPlatform\vstest.console.exe"`
  (full suite ~8 minutes; redirect to a log). Never read whole large files (`Form1.cs`,
  `Form1.Designer.cs`, big tests): Grep -n, then Read <= 80 lines.

## File Map

- `docs/demo/storyboard.md` - single source for scenes, narration lines (= captions), card text, seed data,
  the main order and expected values. The driver and the compose step parse it.
- `WindowsFormsApplication3/Program.cs`, `Services/FileLogger.cs`, `Services/OrderRepository.cs`, `Form1.cs`
  - all data locations routed through one method (Task 2); tests in `PizzaExpress.Tests/Tests/`.
- `tools/DemoDriver/` - `DemoDriver.csproj` plus focused files (stage window, UIA helpers, input, narration,
  storyboard parser, scenes, assertions, timeline, screen recorder).
- `scripts/Record-Demo.ps1` - the one-command pipeline.

## Storyboard file format (Task 1 writes it, Tasks 4-5 parse it)

Plain ASCII markdown. Machine-read sections use pipe tables with exactly these headers:

- `## Look` - `| Key | Value |`: `brand` (hex colour of the app header, `#RRGGBB`), `band` (caption band
  colour), `font` (`Segoe UI`).
- `## Cards` - `| Card | Line | Text |`: cards `title` (scene 0), `trust` (scene 9), `closing` (scene 10).
  Placeholders `{version}`, `{tests}`, `{coverage}` are filled at compose time from measured values.
- `## Narration` - `| ID | Scene | Text |`: IDs like `s2-03`, scenes 0-10, in spoken order. Each Text is
  plain ASCII, first person as Arsh, <= 100 characters (it is spoken by TTS and shown as a caption).
- `## Seed` - `| # | Type | Customer | Phone | Address | Items | Payment | Promo | Notes |` (6-8 orders),
  plus `| Key | Value |` rows for shop details, demo PIN and cash float.
- `## Main order` - the exact UI selections, scene by scene (size, crust, toppings, quantity, drinks, side,
  review edits, customer, delivery, promo code, cash tendered).
- `## Expected` - `| Key | Value |` with money as `$12.34`, e.g. `scene2.liveTotal`, `scene3.reviewSubtotal`,
  `scene3.reviewGst`, `scene3.reviewTotal`, `scene4.promoDiscount`, `scene4.deliveryFee`,
  `scene4.totalDue`, `scene4.change`, `history.mainRow`, `report.total`, `report.gst`, `eod.cashExpected`,
  `eod.counted`, `eod.overShort`.
- `## Not asserted` - checks the UI cannot expose as text (for example the print preview image).

## Task 1: Storyboard

**Files:** create `docs/demo/storyboard.md`; commit it together with this plan.

- [ ] Verify every feature you script against `README.md`, `CHANGELOG.md`, `USER_STORIES.md` (or the
  user-stories doc the repo has) and the code/Designer control Names. Show only features that exist.
- [ ] Write the storyboard in the format above, following spec section 3: an unrecorded seed pass (launch
  with the demo folder, no PIN set means no login; Settings: shop details per the fictional-data rule, a
  demo PIN, a cash float; then 6-8 varied earlier orders: pickup and delivery, cash and non-cash with a
  reference, one promo, one voided with a reason) and the recorded scenes 0-10 with their target times
  (5, 20, 60, 60, 60, 45, 45, 30, 30, 15, 5 seconds; total 6:15). Scene 8 resizes to the minimum size
  (1000x640 logical) and back.
- [ ] Main order: two different pizzas (one with quantity > 1), toppings, drinks and a side; review edits
  (quantity up/down, duplicate, a line note with one chip + free text, Edit pizza changes a size); checkout
  as customer `Arsh`, delivery with fee, a promo code below the manager-approval rate (so no PIN prompt),
  cash with change. Pick a seed order to void on camera in scene 5.
- [ ] Compute every Expected value from the real default prices and rules in code (AppConfig / settings
  defaults, pricing, promo, GST, delivery fee, cash-up formulas), including the seed orders where they feed
  the Sales Report and End of Day. Show the arithmetic in a short appendix so a reviewer can check it.
- [ ] Record for the driver the control Names (AutomationIds) and visible texts it will need per scene,
  in an appendix table `| Scene | Action | Control Name or text |`.
- [ ] Note any spec item that cannot be shown as specified, and what you did instead.
- [ ] Commit: `docs: demo video plan and storyboard`.

## Task 2: Data-folder override (TDD)

**Files:** `WindowsFormsApplication3/Program.cs`, `Services/FileLogger.cs`, `Services/OrderRepository.cs`,
`Form1.cs` (About text ~line 576), tests under `PizzaExpress.Tests/Tests/`, `CHANGELOG.md`.

- [ ] Grep every `SpecialFolder.ApplicationData` use. Today: `Program.cs` lines ~95, ~121, ~145
  (`DefaultDataDirectory`, crash log), `FileLogger.cs` ~19, `OrderRepository.cs` ~27, `Form1.cs` ~576.
- [ ] Tests first (RED): with environment variable `PIZZAEXPRESS_DATA_DIR` set to a non-empty path,
  `Program.DefaultDataDirectory()` returns exactly that path (full path, no `PizzaExpress` subfolder
  appended); unset, empty or whitespace -> `%APPDATA%\PizzaExpress` as today; the logger, the crash log,
  the repository default constructor and the About text all derive from the same method. Tests must restore
  the variable (try/finally) and use temp folders.
- [ ] Implement (GREEN): one method owns the decision; every listed location calls it. No other behaviour
  change.
- [ ] Full Debug suite green (log to a file); report the passing count.
- [ ] `CHANGELOG.md`: add an `## [Unreleased]` entry (create the heading above the newest release if absent):
  "Training/demo mode: set `PIZZAEXPRESS_DATA_DIR` to keep the database, backups and logs in another folder."
  No version bump.
- [ ] Commit: `feat: PIZZAEXPRESS_DATA_DIR data-folder override for training and demo runs`.

## Task 3: ffmpeg and capture proof (environment step, done inline by the controller)

- [ ] `winget install --id Gyan.FFmpeg -e --scope user` (owner-approved); if it fails, stop and ask.
- [ ] Find `ffmpeg.exe`/`ffprobe.exe` (winget links or the package folder) and note their paths.
- [ ] Show a borderless brand-coloured window over the primary work area, capture 5 s with `gdigrab`
  (physical work-area offset and size, `-draw_mouse 1`, 30 fps), make one 4x4 contact sheet and view it.
  Note whether `gdigrab` needed DPI handling.

## Task 4: DemoDriver foundation and seed pass

**Files:** create `tools/DemoDriver/*`. Dependencies: Task 1 storyboard, Task 2 override.

- [ ] `DemoDriver.csproj`: SDK-style, `net48`, `OutputType Exe`, `LangVersion 7.3`, framework references
  `UIAutomationClient`, `UIAutomationTypes`, `System.Speech`, `System.Windows.Forms`, `System.Drawing`;
  DPI-aware manifest (or `SetProcessDpiAwareness` before any UI). Builds with the toolchain above to a log.
- [ ] Command line: `--exe <path>` (Release `WindowsFormsApplication3`/app exe), `--data <dir>`,
  `--storyboard <path>`, `--out <dir>`, `--mode seed|record|all`, `--dry-run` (fast pacing, no voice),
  `--no-voice`, `--voice <name>`, `--record <rawVideoPath>` (Task 5), `--ffmpeg <path>`.
- [ ] Storyboard parser for the tables above (unit-free; validate on load: IDs unique, Text <= 100 chars,
  ASCII only, every Expected key present); fail fast with a clear message.
- [ ] Stage window: plain borderless window in the storyboard `brand` colour covering the primary work area,
  shown behind the app for the whole run, never activated over it.
- [ ] Launch the app with `PIZZAEXPRESS_DATA_DIR` set to `--data`; wait for its main window by UIA; make it
  maximized and foreground.
- [ ] Input: `SendInput` for visible, eased mouse moves (~0.3-0.6 s), clicks, right-clicks and typing
  (per-character, human pace; fast in dry runs). Before every action, abort if the cursor is not where the
  driver left it (+-3 px; someone touched the mouse) or the foreground window is neither the app nor one of
  its dialogs.
- [ ] UIA helpers: find by AutomationId or name under the main window or any top-level window of the app
  process (dialogs); waits with timeouts; read text/value; select tab; set combo/list items by clicking.
- [ ] On any failure, timeout or unexpected dialog: log it, save a screenshot `fail-<n>.png` and a dump of
  the foreground window's UIA tree (names + AutomationIds) to `--out`, close nothing, exit non-zero.
- [ ] Seed pass (`--mode seed`): Settings (shop details, demo PIN, cash float) and the 6-8 seed orders
  from the storyboard, including the void with a reason. Fast, no narration.
- [ ] Driver log `driver.log` in `--out`: every action, every assertion (`PASS key expected actual`).
- [ ] Verify with dry runs (the owner knows the mouse/keyboard will be taken over; the abort guard must work
  first): fresh demo folder each time; seed pass completes with exit code 0; the real DB guard unchanged.
- [ ] Commit: `tools: DemoDriver foundation and seed pass`.

## Task 5: Recorded pass, narration, assertions, timeline

**Files:** `tools/DemoDriver/*`. Dependencies: Task 4.

- [ ] Narration: render every storyboard Narration line to a WAV with `System.Speech` (`--voice`; installed:
  Microsoft Zira Desktop, Microsoft David Desktop) before the recorded pass; measure each duration from the
  WAV. `--no-voice`/`--dry-run`: no TTS; estimate duration as words / 2.5 s + 0.4 s (dry run: no waiting).
- [ ] Recorded pass (`--mode record`): relaunch the app (PIN login now appears), then scenes 1-8 exactly as
  the storyboard's Main order and scene table say. Each narration line is "said" at a timeline point; the
  driver waits at least its duration (plus ~0.4 s) before the line after it, so voice and screen stay in
  sync. Scene 8: restore the window and drag its corner down to the minimum size with visible mouse moves,
  then maximize again. End by clicking Exit.
- [ ] Assertions wherever the UI exposes text, against storyboard Expected: live total / status bar ->
  review totals -> payment total and change -> Order History row (search `Arsh`) -> Sales Report includes
  it -> End of Day cash-up values. Any mismatch aborts the run (screenshot + UIA dump).
- [ ] `timeline.json` in `--out`: recording start reference, and for each scene and narration line its
  start/end in seconds relative to the recording start, plus the WAV path and text; written also on abort
  (with `aborted: true`).
- [ ] Screen recorder (`--record <raw.mkv>`): the driver starts ffmpeg itself (`gdigrab`, primary work area
  in physical pixels, 30 fps, `-draw_mouse 1`, near-lossless x264 ultrafast into `.mkv`), takes the
  recording start from ffmpeg's first progress `time=` report (start = now - reported time), and stops it by
  writing `q` to its stdin and waiting for exit (never kill; on abort too). ffmpeg stderr goes to a log.
- [ ] Verify with a full dry run (no recording, fast pacing): seed + record passes exit 0, every assertion
  PASS, `timeline.json` complete, real DB unchanged. Measure and report the full-pace duration estimate.
- [ ] Commit: `tools: DemoDriver recorded pass, narration, assertions and timeline`.

## Task 6: Record-Demo.ps1 and composition

**Files:** create `scripts/Record-Demo.ps1` (ASCII only). Dependencies: Tasks 3-5.

- [ ] One command: build Release (log), build DemoDriver (log), read version from the Release exe
  (FileVersion, `2.82.0` form), D3 guard before, fresh demo folder, driver `--mode all --record`, D3 guard
  after (abort + loud message if the real DB changed), then compose. Switches: `-DryRun` (driver only, no
  capture, no compose), `-NoVoice` (no TTS; silent outputs only), `-Voice <name>`, `-ComposeOnly <runDir>`
  (re-compose from an existing raw capture + timeline). Measured `{tests}`/`{coverage}` come from the newest
  `TestResults/validate-*/summary.txt` (refuse to compose the trust card unless every step there is PASS).
- [ ] Compose from `timeline.json`: title card (5 s), recorded segment scaled to fit 1920x960 on the brand
  colour above a 120 px dark caption band with captions burned in, trust card (15 s), closing card (5 s),
  all `drawtext` with `Segoe UI`; narration WAVs placed at their timestamps (`adelay` + `amix`); encode
  1920x1080 30 fps H.264 yuv420p CRF 20 + AAC.
- [ ] Deliverables in the run folder: `PizzaExpress-v<version>-demo-Arsh.mp4`,
  `PizzaExpress-v<version>-demo-Arsh-silent.mp4` (captions, no audio stream), `.srt`, `chapters.txt`
  (YouTube style, first chapter `0:00`), `narration-script.md` (lines with timestamps), `contact-sheet.png`
  (4x4), `driver.log`, `timeline.json`, ffmpeg logs.
- [ ] Verify `-ComposeOnly` on a short synthetic run (raw clip + small timeline) without taking over the
  desktop; `ffprobe` checks size/fps/codecs.
- [ ] Commit: `scripts: Record-Demo.ps1 one-command demo recording`.

## Task 7: Validate, record with the owner, check the video (controller)

- [ ] `.\scripts\Validate-Release.ps1` in the background (no driver runs meanwhile); every step PASS; these
  measured numbers go on the trust card.
- [ ] Final whole-branch review (one opus review).
- [ ] Owner prep (<= 6 lines) and one question: "Ready to record?" (with the voice choice).
- [ ] Real recording; on abort fix and re-run the whole thing.
- [ ] Spec section 6 checks: ffprobe, two contact sheets, driver log all PASS, guard untouched, SRT and
  chapters match the timeline. Owner checks: voice quality and "Arsh" pronunciation.
- [ ] Report to the owner (spec section 7); ask whether to keep the tooling branch for the next release.
