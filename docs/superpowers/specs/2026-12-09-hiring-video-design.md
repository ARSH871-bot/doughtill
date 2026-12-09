# "How I built it" video for hiring people - design

Date: 2026-12-09. Owner: Arsh. Status: approved by the owner 2026-12-09.
Builds on: `docs/superpowers/prompts/2026-12-08-demo-video-prompt.md` (the product demo spec) and the finished
demo recording `artifacts/demo/20261209-0902/` (RUN GOOD, 7:40, 105 checks PASS, real data untouched).

## 1. Intent

The owner watched the finished 7:40 product demo and wants a second video that explains the technology and
the logic behind the product, for hiring people (recruiters, hiring managers, and the engineers they bring in
to judge a candidate). The demo shows WHAT the product does; this video shows HOW it is engineered and that
Arsh builds software carefully. A viewer should finish it believing three things:

1. It is a real, working product, not a mock-up (real footage, real numbers).
2. It is engineered well: clear layers, one source of truth for money, data that cannot silently get lost,
   and quality that is measured, not claimed.
3. Arsh works in a disciplined way: small versioned releases, each with a changelog entry and a release check
   that must pass before shipping (only claims that git, the changelog and the release check can show).

Success: a hiring person who watches only the first 60 seconds knows what was built and why it is impressive;
an engineer who watches to the end can ask informed interview questions and finds every claim true.

## 2. Owner decisions (final - do not re-litigate)

- H1 Audience: hiring people. Approach A: a separate video of about 6 minutes; the 7:40 demo stays unchanged
  as the "full product tour" (approach was proposed by Claude; the owner did not object - recorded as
  Claude's call in section 5).
- H2 AI tools are not mentioned anywhere in the video (narration, captions, cards). The video talks about the
  product and how it is built, first person as Arsh.
- H3 Do not explain sensitive tech or logic that keeps the product unique (section 4 sets the line).
- H5 Closing card: "Thank you - Arsh" and "Code and the full product demo on request" (no repository link). The
  owner left the choice to Claude; this keeps H2 (the public repo shows AI tool files) and avoids a version
  mismatch (the public repo has v2.80, the video shows the 2.82 build).
- H4 Voice: Microsoft David Desktop, the same calm rate as the demo (TTS rate -1). Natural pace: no speed-up or
  slow-down of footage or voice, and no trimming of narration to hit a length.
- From the demo spec, still binding: zero budget and free offline tools only; no product code changes; never
  touch real shop data; no file paths, usernames, printing, clipboard, file dialogs or the About box on screen;
  numbers on screen are measured in the session that composes the video; show only what exists; ASCII-only
  `.ps1`/`.yml`; no `Co-Authored-By` trailers; never push, tag, merge or upload without the owner's OK.

## 3. Goals, non-goals, anti-goals

Goals
- About 6 minutes (accept 5:00-7:00), 1920x1080 30 fps H.264 yuv420p + AAC, same brand look as the demo
  (brand colour stage, 120 px dark caption band, Segoe UI), captions burned in, chapters for skimming.
- Every engineering point is shown two ways: a simple diagram, and (where the app can show it) a few seconds
  of real footage from the clean demo recording as proof.
- Every number and factual claim on screen is traced to a source (measured file, code, git) in a facts table
  that the compose step checks.
- One command re-builds the video from the storyboard file, without taking over the desktop.

Non-goals
- No new app features and no app re-recording (the footage comes from `artifacts/demo/20261209-0902/raw.mkv`).
- No source code on screen, no code walkthrough, no IDE.
- No talking-head camera or the owner's own voice (they can re-voice later from `narration-script.md`).

Anti-goals (a failure even if the video technically works)
- Any claim that is not true or not checkable: real shops or customers using it, production use, user counts,
  revenue, invented metrics, or wording that suggests a team or a company.
- Revealing the protected details in section 4.
- Reusing any frame from the old rehearsal captures (they showed the owner's email). Only the clean
  `20261209-0902` run (8/8 stage-coverage PASS) may be used.
- A slow first minute: hiring people skim; the hook and the "what is it" must land in the first 60 s.
- Jargon without a plain-English line first; every technical term gets one sentence a recruiter understands.

## 4. What may and may not be explained (H3)

Explain at the level of principles and well-known patterns:
- The stack by name: C#, .NET Framework 4.8, Windows Forms, SQLite, Dapper, MSTest, GitHub Actions, ffmpeg.
- Layers: screens only read input and show results; business rules live in tested services; storage sits
  behind repositories; everything runs offline on the shop PC.
- One source of truth for every charge: the cart's totals feed review, payment, receipt, history and reports;
  money is stored as charged; reports add up stored values. (Corrected 2026-12-09 after the final review: the
  status-bar live total is calculated separately, so it is not part of this claim.)
- Data safety: automatic, idempotent schema upgrades on start; backups with a status warning; restore refuses
  a file that is not a valid database; voids and removals keep a reason and never delete; staff PINs are
  stored as a salted, slow hash (no algorithm parameters).
- Screen fit: DPI-aware layout from a small 1000x640 window up to large monitors.
- Quality: number of automated tests, coverage and its gate, CI builds and tests, the one-command release
  check, the portable package with a checksum.
- The self-testing demo: a robot drove the real app through UI Automation with real mouse and keyboard input,
  checked the money values while recording, and guarded the real database.

- That GST is charged on the discounted price (standard New Zealand practice, already said in the demo) and
  discount amounts shown on footage (PIZZA10, PIZZA20, the voids and discounts summary) are results and may
  appear; how the discount or GST is calculated or rounded is not explained.

Never on screen or in narration:
- Source code, class or method names, file or folder names, database table or column names.
- The exact price, promo, discount, GST-rounding or cash-up rules and formulas (results on footage are fine;
  the rules behind them are not explained).
- How cart lines and pizza groups work inside, how order IDs are made, how the demo robot is built inside.
- Security settings (hash algorithm parameters, iteration counts, salt sizes, PIN reuse windows).

## 5. Approaches considered

- A (chosen, Claude's call, owner did not object): a separate ~6 minute "How I built it" video composed from
  diagrams + real footage clips + new narration; no desktop takeover; the demo stays the full tour.
- B (rejected): append a 3 minute tech section to the 7:40 demo. One link, but ~11 minutes and the tech part
  starts after minute 7, where most hiring people have stopped watching.
- C (rejected): re-record everything with tech scenes interleaved. Another 10 minute takeover and a re-run
  of a product demo that already passed every check; no gain for this audience.

## 6. The video

Scene plan (targets; each scene within +-30%, total 5:00-7:00):

| # | Scene | Target | Visual | Must convey |
|---|-------|--------|--------|-------------|
| 0 | Title | 6 s | card | "Pizza Express NZ POS - How I built it", "Arsh" |
| 1 | What it is | 30 s | footage montage | a point-of-sale app for a pizza shop: orders, payments, receipts, reports, cash-up; offline on one PC; version 2.82 |
| 2 | How it fits together | 55 s | layer diagram (builds step by step) + stack chips | layers and why: screens stay thin, rules are testable without a screen, storage is swappable, all local |
| 3 | Money you can trust | 60 s | flow diagram + footage (review totals, payment, sales report) | one source of truth; the same number everywhere; GST on the discounted price; reports add stored values |
| 4 | Data that cannot quietly get lost | 55 s | cards/diagram + footage (void with a reason, show removed, backup status) | safe upgrades, backups, restore check, voids keep a reason, PINs hashed |
| 5 | Fits every screen | 25 s | footage (resize to minimum and back) | DPI-aware responsive layout, action bar always visible |
| 6 | Quality you can measure | 50 s | pipeline diagram with measured numbers | tests, coverage vs gate, CI, release check, packaged release with checksum |
| 7 | The demo tested itself | 45 s | diagram + footage | the product demo was recorded by a robot that used the real app and checked {checks} values, with a guard on real data |
| 8 | How I work | 30 s | card list | only sourceable claims: small versioned releases (git tags), a changelog entry for each (CHANGELOG.md), a release check that must pass ({tests} tests, coverage gate), real data never touched by tests or demos; no "tests first", no wording that suggests a team |
| 9 | Closing | 8 s | card | "Thank you - Arsh" + the closing line set by owner decision H5 |

"Version 2.82" means the build shown in the footage (read from the exe); the video never says it is released
or published.

Narration: first person as Arsh (H2), plain English first and the technical term second, each line <= 100
ASCII characters (spoken and shown as a caption), 0.4-0.6 s gap between lines, no dead air over 2.5 s.

Footage clips: taken from `artifacts/demo/20261209-0902/raw.mkv`, located by the demo's narration-line IDs and
times in that run's `timeline.json` (for example "from the start of s3-02 to the end of s3-04"), real time,
cut only on clean moments; the old demo captions and narration are NOT used (the raw capture has no captions
and no audio); the new narration plays over the clip. A clip shorter than its narration holds its last frame
or loops a calm stretch; it is never slowed down.

Diagrams: drawn as PNG frames (1920x960, above the caption band) by a small C# drawing step using
System.Drawing (the installed ffmpeg has no SVG support), in the storyboard's brand look: rounded boxes,
arrows, short labels, Segoe UI. A diagram can build in steps (boxes appear one at a time), each step tied to a
narration line. Diagrams are defined as text in the storyboard, never hand-drawn images.

## 7. How it is made

- Single source: a new `docs/demo/hiring-storyboard.md` in the same table style as `docs/demo/storyboard.md`
  (Look, Cards, Narration) plus tables for scenes, clips, diagrams and the facts table. ASCII only.
- Narration WAVs are rendered with System.Speech exactly as the demo does (same voice, rate and duration
  measurement), without starting the app or taking over the mouse and keyboard.
- Because nothing is recorded live, the timeline is computed: each scene lasts as long as its narration
  (plus gaps) or its visual, whichever is longer; it is written as a `timeline.json` in the demo's shape so the
  existing caption, SRT, chapter, contact-sheet and verdict logic can be reused.
- Compose reuses the demo's ffmpeg logic (cards, caption band, narration mix with `amix normalize=0`, encode);
  no copy-pasted compose blocks: shared code is shared. `scripts/Record-Demo.ps1` must behave exactly as
  today, proved by re-composing `artifacts/demo/20261209-0902` with `-ComposeOnly` and getting the same
  verdict and duration.
- One command (for example `scripts/Make-HiringVideo.ps1`) renders narration and diagrams, cuts clips, composes,
  and checks. Output: `artifacts/demo/<yyyyMMdd-HHmm>-hiring/` with
  `PizzaExpress-how-I-built-it-Arsh.mp4`, `...-silent.mp4`, `.srt`, `chapters.txt`, `narration-script.md`,
  `contact-sheet.png`, logs, and `facts-check.txt`.
- Facts table: every number or factual claim the video states has a row with its source and how it is
  measured at compose time (for example tests and coverage from the newest all-PASS
  `TestResults/validate-*/summary.txt`; the demo's check count from `20261209-0902/driver.log`; the number of
  schema upgrades from the migrator; CI triggers from `.github/workflows`; minimum window size from the
  layout code). Compose refuses to build if a value cannot be measured or differs from the text.

## 8. Checks before calling it done

- ffprobe: 1920x1080, 30 fps, H.264 yuv420p + AAC (silent file: no audio), 5:00-7:00.
- Two contact sheets (first and second half) viewed: every scene present, captions inside the band, diagrams
  readable at 1080p, no code, no paths, no usernames, no protected detail from section 4.
- `facts-check.txt` all PASS; SRT and chapters match the computed timeline; narration audible (volumedetect).
- A final whole-branch review by a fresh reviewer, including a read of every narration line against section 4
  and the anti-goals.
- Owner checks: watch it; voice; whether the GitHub link should be on the closing card.

## 9. Calls Claude made (owner may override)

- Approach A (H1), proposed by Claude, not objected to.
- "How I work" states only what git, the changelog and the release check show (builder check Q2).
- GST-on-the-discounted-price may be said as a result; its calculation is not explained (builder check Q3).
- "Version 2.82" is the build on screen, never called released (builder check Q1).
- Diagrams drawn with System.Drawing because the installed ffmpeg cannot render SVG.
- The demo's clean run `20261209-0902` is the only footage source.

## 10. Left to the builder

The exact storyboard table syntax for scenes, clips, diagrams and facts; the diagram drawing details; how shared
compose code is factored; the exact narration wording within sections 3, 4 and 6 (the owner reviews the
narration as part of the plan or the first composed cut); which demo moments make the best clips.
