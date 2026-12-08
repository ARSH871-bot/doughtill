# Hiring Video ("How I built it") Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** one command, `scripts/Make-HiringVideo.ps1`, builds a ~6 minute narrated, captioned "How I built it"
video for hiring people from a text storyboard, diagrams it draws itself, and clips of the clean demo recording.

**Architecture:** `tools/DemoDriver` gets two non-interactive modes: `selftest` (assertion checks, the pattern of
`guardtest`) and `hiring` (parse `docs/demo/hiring-storyboard.md`, render narration WAVs with the existing
`SpeechVoice`, draw diagram PNGs with System.Drawing, compute `timeline.json` + `segments.json`). The PowerShell
side measures the facts, then composes with ffmpeg using compose helpers shared with `Record-Demo.ps1`. Nothing
starts the app or takes over the mouse and keyboard.

**Tech Stack:** C# 7.3 / .NET Framework 4.8 (System.Speech, System.Drawing, System.Web.Extensions for JSON),
Windows PowerShell 5.1, ffmpeg 9.1 (`gdigrab` not used here).

**Spec:** `docs/superpowers/specs/2026-12-09-hiring-video-design.md` (owner decisions H1-H5 are final).
Branch: `feat/demo-video` (local commits only).

## Global Constraints

- Zero budget, offline, free tools. No product code changes (nothing under `WindowsFormsApplication3/` or
  `PizzaExpress.Tests/`). No NuGet packages anywhere; framework references only (add `System.Web.Extensions`).
- `tools/DemoDriver` stays an SDK-style `net48`, `LangVersion 7.3` exe outside `WindowsFormsApplication3.sln`.
- Video: 1920x1080, 30 fps, H.264 yuv420p CRF 20 + AAC; total 5:00-7:00; each scene within +-30% of its target;
  brand look from the storyboard `## Look`; 120 px dark caption band; Segoe UI; captions never cover content.
- Voice `Microsoft David Desktop`, rate -1 (same as the demo); no speed change of footage or voice; narration
  is never trimmed to hit a length.
- Footage only from `artifacts/demo/20261209-0902/raw.mkv` located through that run's `timeline.json`; never
  any other capture (older ones show the owner's email).
- H2: no AI tool is named or implied anywhere. H3: nothing from spec section 4 "Never on screen" (source code,
  class/method/file/table names, exact price/promo/discount/GST-rounding/cash-up rules, cart/order-ID/robot
  internals, security parameters). H5 closing card: "Thank you - Arsh" and "Code and the full product demo on
  request" (no link). "Version 2.82" is never called released.
- Every number on screen comes from a `{placeholder}` measured at compose time; compose refuses to build when a
  fact cannot be measured.
- Output `artifacts/demo/<yyyyMMdd-HHmm>-hiring/` (git-ignored). Never commit video, audio or images.
- ASCII only in `.ps1`, `.yml` and both storyboards. No `Co-Authored-By` trailer. Never push, tag, merge or upload.
- Every build and ffmpeg command writes a log; read only tails (<= 15 lines). Never run `Record-Demo.ps1`
  without `-ComposeOnly`, and never run DemoDriver modes `seed`, `record`, `all` (they take over the desktop).
- Toolchain: `$env:DOTNET_ROOT="$env:LOCALAPPDATA\Microsoft\dotnet"; $env:PATH="$env:DOTNET_ROOT;$env:PATH"`;
  build `dotnet build tools\DemoDriver\DemoDriver.csproj -c Release` to a log. ffmpeg/ffprobe:
  `%LOCALAPPDATA%\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-9.1-full_build\bin\`.

## Review Focus

1. Text that leaks a protected detail or an AI tool: `Test-BannedText` (Task 6) fails the build on the whole
   words `Claude`, `Anthropic`, `Copilot`, `ChatGPT`, `GPT`, `AI`, `PBKDF2`, `iteration`, `iterations`, `Form1`
   (case-insensitive), on code-style names matching `[A-Za-z]+(Service|Repository|Mapper|Builder)\b`
   (case-sensitive, so plain "service" passes), and on `.cs`, `orders.db`, `:\` in narration, cards or diagrams.
2. A clip shorter than its narration: it plays at real time, then holds its last frame (selftest
   `Plan_ClipShorterThanNarration_HoldsLastFrame`); a longer one is cut, never sped up.
3. Captions too long for the band: wrapped with the demo's measurer; more than 2 lines fails the build.
4. Diagram text that would be unreadable at 1080p: the renderer shrinks the font to at least 22 px, then fails.
5. A stale or partial validation summary feeding `{tests}`/`{coverage}`: facts require all 8 step names PASS.

## File Structure

- `docs/demo/hiring-storyboard.md` - single source: Look, Scenes, Cards, Narration (with Visual), Clips, Diagrams, Facts.
- `tools/DemoDriver/HiringStoryboard.cs` - parser + placeholder filling for the hiring storyboard.
- `tools/DemoDriver/DiagramRenderer.cs` - grid layout and PNG drawing of diagram build steps.
- `tools/DemoDriver/HiringPlan.cs` - demo-timeline reader, computed timeline and segments, JSON writers.
- `tools/DemoDriver/HiringSelfTest.cs` - `--mode selftest` checks for the three files above.
- `tools/DemoDriver/Options.cs`, `Program.cs`, `Storyboard.cs`, `DemoDriver.csproj` - modes, options, shared table reader.
- `scripts/DemoVideo.Common.ps1` - functions shared by both scripts (moved out of `Record-Demo.ps1`).
- `scripts/Record-Demo.ps1` - dot-sources the common file; behaviour unchanged.
- `scripts/Make-HiringVideo.ps1` - facts, driver `--mode hiring`, compose, checks, verdict.

## Storyboard format (Task 1 parses it, Task 4 writes it)

Pipe tables, `Storyboard.SplitRow` rules (`\|` escapes a pipe):
- `## Look` `| Key | Value |`: `brand`, `band`, `font` (copy the values of `docs/demo/storyboard.md`).
- `## Scenes` `| Scene | Title | Target |`: scenes 0-9, targets 6, 30, 55, 60, 55, 25, 50, 45, 30, 8 seconds.
- `## Cards` `| Card | Line | Text |`: cards `title`, `work`, `closing`.
- `## Narration` `| ID | Scene | Visual | Text |`: IDs `h<scene>-<nn>`; Visual is `card:<card>`,
  `diagram:<name>#<step>` or `clip:<clip>`; Text <= 100 chars, first person as Arsh.
- `## Clips` `| Clip | From | To |`: anchors `<demo line id>.start` or `<demo line id>.end` (the `start`/`end`
  fields of that line in the demo run's `timeline.json`).
- `## Diagrams` `| Diagram | Step | Kind | Id | Cell | Text | Target |`: Kind `heading`, `box`, `chip` or
  `arrow`; Cell `col,row` or `col,row,span` on a 6-column x 4-row grid (arrows leave Cell empty and go from
  `Id` to `Target`); an element appears from its Step onward.
- `## Facts` `| Key | Kind | Source |`: Kind `measured` (used as `{key}` in text; keys `version`, `tests`,
  `coverage`, `gate`, `checks`, `upgrades`, `minsize`) or `claim` (Source names the code or doc checked).

---

### Task 1: Hiring storyboard parser and selftest mode

**Files:** Create `tools/DemoDriver/HiringStoryboard.cs`, `tools/DemoDriver/HiringSelfTest.cs`.
Modify `Options.cs` (`RunMode.SelfTest`, `--mode selftest`; update the usage message), `Program.cs` (dispatch;
selftest starts no app, no stage, no recorder), `Storyboard.cs` (`ReadTables` becomes `internal static`).

**Interfaces:**
- Produces: `HiringStoryboard.Parse(string text)`, `HiringStoryboard.Load(string path)`; fields `Look`
  (`Dictionary<string,string>`), `Scenes` (`List<SceneInfo>`), `Cards` (`List<CardLine>`), `Lines`
  (`List<HiringLine>`), `Clips` (`Dictionary<string,ClipSpec>`), `Diagrams`
  (`Dictionary<string,List<DiagramElement>>`), `Facts` (`List<FactRow>`); `HiringStoryboard Fill(IDictionary<string,string> facts)`;
  `IEnumerable<NarrationLine> NarrationLines()`.
  `HiringLine {Id, Scene, Visual, Text}` with `VisualKind` (`card|diagram|clip`), `VisualName`, `DiagramStep`;
  `ClipSpec {Name, From, To}`; `DiagramElement {Step, Kind, Id, Col, Row, Span, Text, Target}`;
  `FactRow {Key, Kind, Source}`.
  `static int HiringSelfTest.Run(DriverLog log)` returns the failure count, logging `PASS <name>` / `FAIL <name>: <why>`.
- Errors: all problems collected, then one `UsageException` listing them (the `Storyboard.Parse` pattern).

- [ ] **Step 1: Write the selftest cases first** (a minimal valid storyboard string in the test file):
  `Parse_Valid_ReadsAllTables` (counts per table; `Lines[0].VisualKind == "card"`; a `diagram:layers#2`
  line has `DiagramStep == 2`), `Parse_NonAscii_Fails`, `Parse_TextOver100_Fails`, `Parse_DuplicateId_Fails`,
  `Parse_UnknownVisualKind_Fails`, `Parse_VisualTargetMissing_Fails` (card, diagram step or clip not defined),
  `Parse_SceneWithoutLine_Fails`, `Fill_ReplacesPlaceholders`, `Fill_UnknownPlaceholder_Fails`
  (`{nope}` in a line), `Fill_FactNotInFactsTable_Fails`.
- [ ] **Step 2:** build, run `DemoDriver.exe --mode selftest --out artifacts\demo\selftest`; Expected: build
  error or FAIL lines (types missing).
- [ ] **Step 3:** implement the parser and `Fill` (placeholders `{key}` in narration, cards and diagram text).
- [ ] **Step 4:** run the selftest; Expected: every case PASS, exit 0. Run `--mode guardtest` help/usage
  unchanged (`--mode bogus` still exits with the usage error).
- [ ] **Step 5: Commit** `tools: hiring storyboard parser and selftest mode`.

### Task 2: Diagram renderer

**Files:** Create `tools/DemoDriver/DiagramRenderer.cs`; extend `HiringSelfTest.cs`.

**Interfaces:**
- Consumes: `DiagramElement`, `HiringStoryboard.Look` (Task 1).
- Produces: `static Rectangle DiagramRenderer.CellRect(int col, int row, int span)` (canvas 1920x960, 80 px
  margin, 6x4 grid, 24 px gutters); `static List<string> DiagramRenderer.Render(string name,
  IList<DiagramElement> elements, IDictionary<string,string> look, string outDir)` writing
  `<outDir>\diagrams\<name>-<step>.png` for steps 1..max and returning the paths in step order.

- [ ] **Step 1: Write selftest cases:** `Diagram_CellRect_GridMath` (`CellRect(1,1,1)` starts at 80,80;
  `CellRect(1,1,6).Right == 1840`), `Diagram_StepsAccumulate` (a step-1 box and a step-2 box give 2 PNGs;
  pixel at the step-2 box centre differs between them), `Diagram_ArrowUnknownId_Fails`,
  `Diagram_CellOutsideGrid_Fails`, `Diagram_BoxesOverlap_Fails`, `Diagram_TextTooLong_Fails` (a 300-char
  box text in one cell), `Diagram_Png_Is1920x960`.
- [ ] **Step 2:** run selftest; Expected: the new cases FAIL.
- [ ] **Step 3:** implement: brand-colour background, rounded boxes (white fill, dark text), chips (band
  colour, white text), headings (white, bold), arrows (white, 6 px, head at the target box edge), Segoe UI
  with anti-aliasing, font shrinking from 40 px to a 22 px floor, then `DriverFailure`.
- [ ] **Step 4:** run selftest; Expected: all PASS. View one rendered PNG with the Read tool.
- [ ] **Step 5: Commit** `tools: diagram renderer for the hiring video`.

### Task 3: Plan, timeline and `--mode hiring`

**Files:** Create `tools/DemoDriver/HiringPlan.cs`; modify `Options.cs` (`RunMode.Hiring`, options
`--facts <json>`, `--demo-timeline <path>`), `Program.cs`, `DemoDriver.csproj` (`System.Web.Extensions`);
extend `HiringSelfTest.cs`.

**Interfaces:**
- Consumes: Tasks 1-2; `SpeechVoice` / `EstimateVoice` (`IVoice.Clip(NarrationLine)` gives seconds + WAV path).
- Produces: `DemoTimeline.Load(string path)` with `double Anchor(string anchor)` (`s3-02.start`);
  `HiringPlan.Build(HiringStoryboard sb, IDictionary<string,double> lineSeconds, DemoTimeline demo)`;
  `double Total`; `WriteTimeline(string path, string voice, int rate)` (same shape as the demo
  `timeline.json`: `aborted:false`, `recorded:false`, `voice`, `rate`, `scenes[{scene,title,target,start,end,done}]`,
  `lines[{id,scene,text,wav,start,audioEnd,end,duration}]`); `WriteSegments(string path)`:
  `[{kind,name,step,png,start,end,srcStart,play,hold}]` (`png` for diagrams; `srcStart/play/hold` for clips).
- Timing rules: first line starts at 0.6 s; each next line starts 0.5 s after the previous `audioEnd`;
  `end == audioEnd`; scene 0 starts at 0, other scenes at their first line's start; each scene ends where the
  next starts; `Total` = last `audioEnd` + 1.5 s. Segment i covers [line i start (0 for the first), line i+1
  start or `Total`); consecutive lines with an identical Visual merge into one segment. Clip: `srcStart =
  Anchor(From)`, `srcLen = Anchor(To) - srcStart` (must be > 0); `play = min(duration, srcLen)`,
  `hold = duration - play`.
- `--mode hiring` needs `--storyboard`, `--out`, `--facts`, `--demo-timeline`; `--voice`, `--rate`,
  `--no-voice` as today. It fills the storyboard, renders WAVs into `<out>\narration`, renders every diagram,
  builds the plan, writes `timeline.json` and `segments.json`, logs per-scene actual vs target, and never
  starts the app, the stage window or the recorder.

- [ ] **Step 1: Write selftest cases:** `Plan_LineTiming` (two lines of 2.0 s and 3.0 s: starts 0.6 and 3.1,
  `Total` 7.6), `Plan_SegmentsMergeSameVisual`, `Plan_ClipShorterThanNarration_HoldsLastFrame` (src 2.0 s,
  segment 5.0 s: play 2.0, hold 3.0), `Plan_ClipLonger_IsCut` (src 9.0 s, segment 4.0 s: play 4.0, hold 0),
  `Plan_ClipAnchorMissing_Fails`, `Plan_ClipNegativeLength_Fails`, `Plan_SceneStarts` (scene 0 at 0),
  `Timeline_RoundTrips` (written JSON read back with `JavaScriptSerializer` has the same counts and times).
- [ ] **Step 2:** run selftest; Expected: the new cases FAIL.
- [ ] **Step 3:** implement `DemoTimeline`, `HiringPlan`, the mode and the options.
- [ ] **Step 4:** run selftest; Expected: all PASS. Then run `--mode hiring --no-voice` against a small
  fixture storyboard you write under `artifacts\demo\hiring-fixture\` with `--demo-timeline
  artifacts\demo\20261209-0902\timeline.json`; Expected: exit 0, `timeline.json`, `segments.json`, PNGs.
- [ ] **Step 5: Commit** `tools: hiring plan, computed timeline and --mode hiring`.

### Task 4: The hiring storyboard (content)

**Files:** Create `docs/demo/hiring-storyboard.md`.

**Interfaces:** Consumes the format above and `--mode hiring` (Task 3) to validate.

- [ ] **Step 1:** verify each claim against the code or docs before writing it (layers, single money source,
  stored-as-charged money, report sums, schema upgrades on start, backups + status warning, restore refusing
  a non-database file, voids/removals with a reason and no delete, hashed PINs, DPI-aware layout and minimum
  size, CI on push and pull request + release on tag, portable package with SHA256). Record each as a Facts
  `claim` row with its source; numbers become `measured` placeholders.
- [ ] **Step 2:** write the scenes per spec section 6 (titles, targets, must-convey items), narration lines
  (plain English first, then the term; hook and "what it is" inside the first 60 s), diagrams (`layers`,
  `money`, `safety`, `quality`, `robot`), clips chosen from clean demo moments (scene 3 review totals and
  payment, scene 5 void with a reason and show removed, scene 6 sales report, scene 8 resize; never scene 1
  launch), and cards (`title`, `work`, `closing` per H5).
- [ ] **Step 3:** validate: `--mode hiring --no-voice` with a facts file holding plausible values; Expected:
  exit 0; scene estimates within +-30% of targets; view every diagram PNG (readable, nothing from section 4).
- [ ] **Step 4:** self-check every line against H2, H3 and the anti-goals; write the check in the report.
- [ ] **Step 5: Commit** `docs: hiring video storyboard`.

### Task 5: Shared compose helpers

**Files:** Create `scripts/DemoVideo.Common.ps1`; modify `scripts/Record-Demo.ps1`.

**Interfaces:** Produces, moved verbatim (behaviour unchanged): `Write-Step`, `Format-Num`, `Quote-Arg`,
`Write-TextFile`, `Invoke-Native`, `Invoke-NativeLive`, `Show-LogTail`, `Initialize-Toolchain`, `Find-Ffmpeg`,
`Find-Ffprobe`, `Get-AppVersion`, `Get-TableRows`, `Read-ValidationSummary`, `Format-Clock`, `Format-Srt`,
`New-Measurer`, `Get-WrappedCaption`, `Get-ChapterList`, `Get-CardFilters`; plus three new functions cut out of
`Invoke-Compose` with no behaviour change: `Get-FitFilter` (scale to fit 1920x960 on the brand colour),
`Get-CaptionFilterParts` (caption `drawtext` parts for timeline lines) and `Invoke-NarrationMix`; their
parameters are the variables each block reads today. `Read-ValidationSummary` additionally requires all eight
step names (`build-debug` .. `screenshots`) to be present and PASS.

- [ ] **Step 1:** copy `artifacts\demo\20261209-0902\{raw.mkv,timeline.json,driver.log,narration\}` to
  `artifacts\demo\recompose-check\` (never compose inside `20261209-0902`).
- [ ] **Step 2:** move the functions; `Record-Demo.ps1` dot-sources `DemoVideo.Common.ps1`.
- [ ] **Step 3:** run `Record-Demo.ps1 -ComposeOnly artifacts\demo\recompose-check`; Expected: `RUN GOOD
  (final duration 7:40)`, both mp4 durations 460.033 s (ffprobe), SRT identical to the original run's.
- [ ] **Step 4:** parse check and ASCII byte check of both `.ps1` files; Expected: 0 errors, 0 non-ASCII bytes.
- [ ] **Step 5: Commit** `scripts: share demo compose helpers`.

### Task 6: `Make-HiringVideo.ps1` and the video

**Files:** Create `scripts/Make-HiringVideo.ps1`.

**Interfaces:** Consumes Tasks 3-5. Params: `-DemoRun` (default `artifacts\demo\20261209-0902`), `-Voice`
(default `Microsoft David Desktop`), `-NoVoice`, `-FfmpegPath`, `-SelfTest`. Functions:
`Get-HiringFacts([string]$repoRoot, [string]$demoRun)` -> hashtable `version`, `tests`, `coverage`, `gate`,
`checks`, `upgrades`, `minsize`; `Measure-DemoChecks([string]$logText)` -> int (last
`assertions so far: N PASS, 0 FAIL`; throws when FAIL > 0); `Measure-SchemaUpgrades([string]$migratorText)`
-> int; `Measure-MinSize([string]$layoutText)` -> `'1000x640'`; `Test-BannedText([string[]]$texts)` -> list of hits.

- [ ] **Step 1: Write `-SelfTest` cases first:** `Measure-DemoChecks` on `"... assertions so far: 105 PASS, 0 FAIL"`
  -> 105 and on `"... 104 PASS, 1 FAIL"` -> throws; `Measure-SchemaUpgrades` on the real migrator -> 7;
  `Measure-MinSize` on the real layout file -> `1000x640`; `Test-BannedText` finds `Claude`, `Form1` and
  `MoneyTruthService` and passes `"I check every release"` and `"a point-of-sale service"`; a 3-line caption
  fails the fit check; `Read-ValidationSummary` on a fixture folder whose summary has only 4 steps throws.
- [ ] **Step 2:** run `Make-HiringVideo.ps1 -SelfTest`; Expected: FAIL (functions missing).
- [ ] **Step 3:** implement: build DemoDriver (log); measure facts -> `facts.json` + `facts-check.txt`
  (refuse if any fails); banned-text check on the filled storyboard; driver `--mode hiring`; compose segments
  (cards with `Get-CardFilters`; diagrams as stills; clips trimmed from raw.mkv with `-ss srcStart -t play`,
  `Get-FitFilter`, then `tpad=stop_mode=clone:stop_duration=hold`), captions in the band, narration mix,
  encode; silent copy; SRT, `chapters.txt` (`Get-ChapterList`), `narration-script.md`, 4x4 `contact-sheet.png`;
  verdict `HIRING VIDEO GOOD` or `HIRING VIDEO NOT GOOD: <reasons>` (total 5:00-7:00, scenes +-30%, facts PASS,
  longest gap without narration <= 2.5 s) with a non-zero exit when not good.
- [ ] **Step 4:** run `-SelfTest` (Expected: all PASS), then the full command; Expected: verdict GOOD,
  ffprobe 1920x1080 30/1 h264 yuv420p + aac (silent: no audio), 5:00-7:00, volumedetect max near -3 dB; SRT
  entries and chapter times equal the computed `timeline.json` lines and scene starts.
- [ ] **Step 5:** view two 4x4 contact sheets (first and second half): every scene present, captions inside the
  band, diagrams readable, no code, paths, usernames or protected detail.
- [ ] **Step 6: Commit** `scripts: Make-HiringVideo.ps1 one-command hiring video`.

### Task 7: Final checks and report (controller)

- [ ] Whole-branch review of the hiring work (one opus review), including every narration line against spec
  section 4, H2 and the anti-goals; one fix wave if needed.
- [ ] Report to the owner: absolute path of the video, length, what it shows, the facts table results, what
  could not be checked (voice), and how to re-build (`.\scripts\Make-HiringVideo.ps1`).
