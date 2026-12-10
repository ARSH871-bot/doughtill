# YouTube Video ("Pizza Express, explained for everyone") Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** one command, `tools/youtube/yt.py build`, makes a natural, engaging, perfectly finished YouTube video (at most 30
minutes) that lets anyone understand, learn and try Pizza Express, plus every file the owner uploads.

**Architecture:** a port of the owner-approved Aether pipeline (`C:\Users\vhora\Aether\.ci-results\interview\youtube\`):
a script file drives everything; Kokoro speaks each line offline; each chapter is an HTML/SVG page with CSS animation recorded
frame by frame in Edge (Playwright); real footage is cut from the clean demo recording, cropped, zoomed and composited under
the page; ffmpeg mixes voice and ducked music and encodes; every rule is measured and a failing build is refused.

**Tech Stack:** Python 3.13 (Aether's `yt-env` with Playwright, `voice-env` with kokoro-onnx, reused read-only), Edge,
ffmpeg 9.1, `unittest`.

**Spec:** `docs/superpowers/specs/2026-12-10-youtube-video-design.md` (approved 2026-12-10; sections 1-16 binding).

## Global Constraints

- Zero budget, offline, local. No app or product-test changes (nothing under `WindowsFormsApplication3/` or
  `PizzaExpress.Tests/`). Code lives in `tools/youtube/` on local branch `feat/demo-video` (never pushed); outputs in
  `artifacts/youtube/<yyyyMMdd-HHmm>/` (git-ignored). Never commit media. Never upload.
- Reuse, read-only, without copying binaries: Python `C:\Users\vhora\Aether\.ci-results\interview\yt-env\Scripts\python.exe`
  (Playwright, Edge `channel="msedge"`), voice `...\interview\voice-env\Scripts\python.exe`, model files
  `...\interview\voice-model\` verified against its `SHA256SUMS.txt` before every voice run; network shut in the voice process.
- Voice Kokoro v1.0 `am_michael`; music: Aether's licence-recorded track under `...\interview\youtube\music\` (or another CC0
  track with its licence recorded beside the build); a no-music version too.
- Footage only from `artifacts/demo/20261209-0902/raw.mkv` + its `timeline.json`; no new recording (spec section 16);
  missing moments are drawn and labelled "illustration".
- Audience: everyone (not hiring). Length at most 30:00. Spec sections 8, 9 and 15 rules are build gates.
- Facts from the released v2.82.0: tests 867, coverage 96.6, gate 75 (`TestResults/validate-v2.82/summary.txt`, all PASS),
  demo checks 105 (`artifacts/demo/20261209-0902/driver.log`), schema upgrades 7, minimum window 1000x640, licence MIT
  (`LICENSE`), releases URL `https://github.com/ARSH871-bot/pizza-ordering-system/releases`.
- Protected details (spec 12) and anti-goals (spec 4) hold for every word and frame.
- ASCII in `.py`, `.ps1`, `.md` written here. No `Co-Authored-By` trailer. Every heavy command logs to a file; read tails only.

## Review Focus

1. A highlight box that sits beside, not on, the control it names: clip specs carry the control rectangle; a test fails a
   highlight more than 2 px off (Task 3).
2. A long narration line over short footage that freezes: the clip must hold with eased pan/zoom; `freezedetect` (d=4) gate
   on a tiny build with a long line over a 2 s clip (Task 3).
3. Kokoro misreading money and codes ("$46.21", "PIZZA10", "GST", "1000x640", "Arsh"): the spoken form comes from a
   pronunciation table; a test checks each written form maps to its spoken form (Task 1).
4. A crop that slices through a word or button: crops come from a fixed zoom set and are tested against the control
   rectangles listed in the clip spec (Task 3).
5. Facts drifting from the release (the 875-test demo build): facts read only the v2.82.0 sources; a test with a summary
   showing 875 is refused (Task 1).

## File Structure

- `tools/youtube/yt.py` - CLI (`facts`, `script`, `voice`, `preview <chapter>`, `build`, `check <folder>`) and orchestration.
- `tools/youtube/textcheck.py` - script parsing, plain words, readability (grade, sentence length, words a minute), spelling,
  pronunciation table, hook check.
- `tools/youtube/facts.py` - measured facts from the release sources.
- `tools/youtube/voice.py` - Kokoro runner (hash check, offline, cache by text+voice+speed).
- `tools/youtube/footage.py` - clip specs, cutting, cropping, highlight geometry, compositing.
- `tools/youtube/scenes/` - `pages.py`, `record.py`, `art.py`, `chapters.py`, `audio.py`, `outputs.py`, `style.css`,
  `runtime.js` (ported from Aether, Aether-specific parts removed).
- `tools/youtube/script.md` - the narration and scene plan (single source); `words.txt` - spelling list;
  `pronounce.txt` - written form -> spoken form.
- `tools/youtube/test_yt.py` (+ `test_footage.py`, `test_scenes.py`) - `unittest`; `mutate_yt.py` - deliberate-break proofs.

Test command for every task: `<yt-env python> -I -m unittest discover -s tools/youtube -p "test_*.py" -v` (log to file).

---

### Task 1: Engine port - text checks, facts, voice

**Files:** create `tools/youtube/yt.py`, `textcheck.py`, `facts.py`, `voice.py`, `test_yt.py`, `words.txt`, `pronounce.txt`.

**Interfaces:**
- Produces: `facts.measure(repo: Path) -> dict[str,str]` (keys `version, tests, coverage, gate, checks, upgrades, minsize,
  licence, releases_url`; raises `Refused` on a missing or non-PASS source or a summary whose tests differ from the v2.82.0
  release); `textcheck.parse_script(text) -> Script` (chapters with id, title, target, engineers flag; lines with id
  `c<chapter>-<n>`, text, visual cue); `textcheck.check_script(script, facts) -> list[str]` (problems: banned plain words
  before their explanation, grade > 7, sentence > 20 words, average > 14, > 150 wpm estimate, spelling, hook missing in
  15 s, unknown placeholder); `textcheck.spoken(text, facts) -> str` (placeholders filled, pronunciation table applied);
  `voice.speak(lines: list[tuple[id,str]], out: Path, voice="am_michael", speed=1.0) -> dict[id, Path]`.
- [ ] Step 1: Port Aether's tests for these functions first (rename Aether facts to Pizza Express), add:
  `test_facts_refuse_demo_build_count` (a summary with 875 tests -> Refused), `test_spoken_money_and_codes`
  (`"$46.21"` -> "forty-six dollars and twenty-one cents", `"PIZZA10"` -> "pizza ten", `"GST"` -> "G S T", `"Arsh"` -> the
  pronunciation-table spelling), `test_plain_word_before_explanation_fails`, `test_grade_over_7_fails`.
- [ ] Step 2: Run; Expected: FAIL (modules missing).
- [ ] Step 3: Port and adapt the implementation from Aether `yt.py`/`voice.py` (remove `film`, `interview`, `video` imports).
- [ ] Step 4: Run; Expected: all PASS. `yt.py facts` prints the nine facts; `yt.py voice` on a 3-line sample renders WAVs
  with `am_michael` (log shows the model hash check and "network off").
- [ ] Step 5: Commit `tools: YouTube video engine (text checks, facts, voice)`.

### Task 2: Pages, frame recorder and polish gates

**Files:** create `tools/youtube/scenes/pages.py`, `record.py`, `art.py`, `style.css`, `runtime.js`, `test_scenes.py`,
`mutate_yt.py`.

**Interfaces:**
- Consumes: Task 1 `Script`, line timings.
- Produces: `pages.write(chapter_plan, folder) -> Path`; `record.frames(page, seconds, fps=30) -> FrameReport` (per frame:
  every text box's rect, font size, colour, contrast, safe-area and overlap results); `record.problems(report) -> list[str]`
  implementing spec 9 + 15 layout and motion rules; `art.character(name, pose) -> svg` for Mia, Sam, Arsh, robot.
- [ ] Step 1: Tests first: each spec 9/15 layout rule gets a page that breaks it on purpose and must be reported
  (`test_text_outside_safe_area`, `test_misaligned_left_edges`, `test_centre_off_by_2px`, `test_overlap`,
  `test_text_under_32px`, `test_contrast_below_4_5`, `test_orphan_word`, `test_popin_without_easing`,
  `test_flicker_under_10_frames`), plus one clean page that reports nothing.
- [ ] Step 2: Run; Expected: FAIL.
- [ ] Step 3: Port Aether `scenes/pages.py`, `record.py`, `art.py`, `style.css`, `runtime.js`; keep its frame-exact clock.
- [ ] Step 4: Run; Expected: all PASS; `mutate_yt.py` shows each check catching its break. Render a 2-chapter tiny job and
  view its frames.
- [ ] Step 5: Commit `tools: YouTube scene pages, frame recorder and polish gates`.

### Task 3: Footage - cut, crop, zoom, highlight, composite

**Files:** create `tools/youtube/footage.py`, `test_footage.py`.

**Interfaces:**
- Consumes: demo `timeline.json` anchors (`<line id>.start|.end` with optional `+/-seconds`), Task 2 pages (a placeholder
  element marks where the clip sits).
- Produces: `ClipSpec(name, start_anchor, end_anchor, zoom, centre, controls: list[Rect], highlights: list[(t, control)])`;
  zoom from the fixed set `{1.0, 1.25, 1.5, 1.6}`; `footage.cut(spec, seconds) -> Path` (real time; if the narration is
  longer, hold the last frame with an eased pan/zoom; never a speed change); `footage.problems(spec) -> list[str]` (crop
  cuts a listed control, highlight more than 2 px off its control, zoom outside the set); compositing into the recorded
  frames at the placeholder's measured rect.
- [ ] Step 1: Tests first: `test_crop_cutting_a_control_fails`, `test_highlight_3px_off_fails`,
  `test_zoom_outside_set_fails`, `test_long_line_holds_with_motion` (2 s clip under a 6 s line: freezedetect d=4 finds no
  still stretch), `test_no_speed_change` (output frame count == source frames for the played part).
- [ ] Step 2: Run; Expected: FAIL.
- [ ] Step 3: Implement with ffmpeg (input seeking, crop, scale to the placeholder size, overlay); control rectangles are
  given in source pixels in the clip spec and checked on a frame by eye in the report.
- [ ] Step 4: Run; Expected: all PASS; render one real clip (review totals) and view its frames.
- [ ] Step 5: Commit `tools: YouTube footage cut, crop, zoom and highlight`.

### Task 4: The script and the viewer panel

**Files:** create `tools/youtube/script.md`; extend `words.txt`, `pronounce.txt`.

**Interfaces:** Consumes Task 1 checks and Task 3 clip specs (each real-footage cue names a clip with its anchors).
- [ ] Step 1: Write chapters 0-17 exactly as spec section 6 (cast, analogies, worked example, limits, how to get it, the
  disclaimer, chapter 17 for engineers), using `{placeholders}` for every number, clip cues for real footage and
  "illustration" cues for the three missing moments.
- [ ] Step 2: `yt.py script` -> Expected: no problems; estimated total at most 30:00.
- [ ] Step 3: Viewer panel (spec 8): five fresh read-only reviewers (shop owner with low tech confidence, skimming
  teenager, non-native English speaker, older viewer, software engineer) each list confusing or untrue points; answer
  every point (fix or show it does not apply) and record it in `tools/youtube/panel.md`.
- [ ] Step 4: Commit `docs: YouTube video script and viewer panel`.

### Task 5: Chapters, sound, full build and outputs

**Files:** create `tools/youtube/scenes/chapters.py`, `audio.py`, `outputs.py`; extend tests.

**Interfaces:** Consumes Tasks 1-4. Produces the run folder of spec section 11.
- [ ] Step 1: Tests first for audio and outputs: loudness about -14 LUFS and true peak <= -1 dBTP measured; music >= 18 dB
  under the voice on every line; captions <= 2 lines x 42 chars, >= 1 s, within 100 ms of speech; title < 70 chars;
  thumbnail readable at 168x94 (text height check); description contains the disclaimer, the releases URL and the computer
  voice note.
- [ ] Step 2: Run; Expected: FAIL. Step 3: implement (port Aether `chapters.py`, `audio.py`, `outputs.py` and adapt).
- [ ] Step 4: `yt.py build` -> Expected: every gate PASS (no PROBLEM lines), duration <= 30:00, freezedetect clean; view two
  contact sheets per half and the last frame of every chapter at full size; a frames-only reviewer reports nothing open.
- [ ] Step 5: Commit `tools: YouTube chapters, sound and outputs`.

### Task 6: Final review and handoff (controller)

- [ ] One whole-work review on the most capable model (honesty, plain words, perfection rules), one fix wave, re-build.
- [ ] Controller views every chapter's frames, listens to the first and last minute's loudness report, then reports to the
  owner: paths, length, chapters, what to upload, what to check by ear.
