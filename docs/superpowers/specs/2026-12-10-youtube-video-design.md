# Pizza Express, explained for everyone: the YouTube video - design

Date: 2026-12-10. Owner: Arsh. Status: approved 2026-12-10 (owner handed every open choice to Claude).
Prior art (owner-approved on 2026-12-10 for another project): `C:\Users\vhora\Aether\.ci-results\interview\youtube\DESIGN.md`
and its pipeline (`yt.py`, `voice.py`, `scenes\*.py`, tests and mutation tests). This design reuses that standard.

## 1. Intent and why

The owner watched the 7:40 product demo and the 6:44 "How I built it" video and found both unnatural, boring and too
technical. The new video goes on the owner's YouTube channel for everyone, especially the people who could use the app.
It is NOT an interview or hiring piece (owner, 2026-12-10): it speaks to viewers and users, not to employers.

A viewer with no technical background must be able to understand what the app does, learn to use every part of it, see why
they can trust it with money, and know how to get it - without a single confusion - and enjoy watching.

Why the old videos felt that way (what this design removes): an old robotic voice; the whole app shrunk so nothing is
readable on a phone; one even pace with no story and no hook; still slides; words like "idempotent" and "unit tests".

## 2. Audience and what they do next (owner handed this choice to Claude)

- Main audience: small pizza and takeaway shop owners and staff, and everyday viewers curious how a shop till works.
- Optional last chapter: curious engineers.
- After watching, a viewer should: understand it, know they can try it for free (MIT licence, portable zip on the GitHub
  releases page, Windows 10 or 11), try it on a spare Windows PC first, and comment with what their shop would need.
  Plus subscribe. No promise of support or future releases.

## 3. Goals

1. **Understood by everyone** (measured, section 8).
2. **Complete:** a viewer can learn to use every screen by watching (a guided tour of a whole shop day), with chapters so
   anyone can jump to what they need.
3. **Natural and engaging:** a story with a hook in the first 15 seconds, characters, movement on screen all the time, a
   natural voice, quiet music, one idea per scene, the real app shown large enough to read on a phone.
4. **True:** every claim matches the released v2.82.0; numbers measured at build time from the release's own evidence
   (867 tests, 96.6% coverage - not the 875 of the unreleased demo build); limits said plainly.
5. **Perfectly finished:** every frame aligned and clean (owner rule: never messy) and every sound level measured (section 9).
6. **Ready for YouTube:** files the owner uploads (section 11). Nothing is uploaded by Claude.

Length: no target; the story takes the time it needs, but the whole video is at most **30:00** (owner limit). Expected
roughly 15-25 minutes because the tour covers every feature; every chapter is skippable.

## 4. Non-goals and anti-goals

Non-goals: no app changes; no talking-head camera; no new product features; no translation (YouTube can translate captions).

Anti-goals (a failure even if the video technically works):
- Jargon in the main chapters, or any term used before it is explained in everyday words.
- A still screen for 4 seconds or more; tiny unreadable app footage; text the viewer cannot read before it changes.
- Any untrue or uncheckable claim: real shops using it, production use, certification, legal or tax advice, security
  guarantees, "never fails", user numbers, or anything about the 875-test demo build.
- Hiring or interview framing ("I built this to show employers...").
- Confusing viewers with the PizzaExpress restaurant chain (section 6, first chapter and description).
- Any frame showing real shop data, a file path, a username, an email, another window, a file dialog or the About box.
- Statements about which tools were used to write the code (neither claimed nor denied; the video is about the product).

## 5. Approaches (chosen: A, owner handed the choice to Claude)

- **A. Reuse the Aether video pipeline, adapted for Pizza Express (chosen).** Each scene is an HTML/SVG page with CSS
  animation, recorded frame by frame in the Edge browser already on this PC (Playwright, `channel="msedge"`, every animation
  paused and set to the frame time before each screenshot); real footage from the clean demo recording, cropped and zoomed to
  the part that matters with highlight boxes; Kokoro voice; quiet licensed music; the same measured checks. The owner already
  approved this standard; both channel videos will look alike.
- **B. Extend this repo's C#/PowerShell video tools.** Rejected: still slides are what felt boring.
- **C. Re-record the whole app with a new robot storyboard.** Rejected as the default: the existing footage covers every
  feature; a short extra recording is allowed only for a shot the tour needs and the footage lacks (section 7).

## 6. The story (chapters; each says it, shows it, then repeats it in a few words)

The narrator is Arsh, speaking as himself, warm and plain. A small cast keeps one colour each throughout: **Mia** (staff at
the counter), **Sam** (a customer), and **the shop** (Arsh, the owner). Characters are simple drawn figures; the real app
appears in "this is the real app" moments, zoomed in, with a small tag "real app, demo data".

| # | Chapter | What the viewer learns | Picture | Real footage (from 20261209-0902) |
|---|---|---|---|---|
| 0 | Hook (first 15 s) | Friday rush: paper slips, a wrong total, the drawer does not match at closing. "What if the till did the careful parts for you?" "Hi, I'm Arsh. This is Pizza Express: a free till app for small pizza shops." | a busy counter, slips flying, a drawer that does not add up | - |
| 1 | What it is | Runs on one Windows PC, no internet needed, free (MIT licence). Not connected to the PizzaExpress restaurants. What the tour will cover. | a shop PC, a map of the chapters | the main screen, large |
| 2 | Opening up | Staff log in with a PIN, and why a PIN matters | Mia at the counter | PIN keypad |
| 3 | Taking an order | Size, crust, toppings, quantity, drinks, sides; the running total | Sam ordering | order screen, zoomed by area |
| 4 | Fixing mistakes | More or fewer, copy a line, add a note, change a pizza, clear safely | Sam changing his mind | cart edits, Edit pizza, Clear Order asks first |
| 5 | Taking payment | Customer details, a promo code is a discount, sales tax (GST) explained in one sentence, cash and change, cards (only a reference kept), receipt | the money moving | checkout, promo, change, receipt preview |
| 6 | When things go wrong | Cancel an order with a reason, hide one by mistake, bring it back into view, reprint a receipt - nothing is ever thrown away | a page marked, never torn out | Order History void, remove, show removed |
| 7 | How was today? | The sales report in plain words | a simple chart | Sales Report |
| 8 | Closing up | Counting the drawer: start money + cash sales = what should be there; over or short | a drawer and a counted pile | End of Day cash-up, Z-report preview |
| 9 | Setting up your shop | Shop name and details on every receipt, prices, the PIN, the starting cash, daily backups and the red warning | a receipt header filling in | Settings |
| 10 | Any screen | Small laptop or big screen, the buttons stay in view | a window shrinking | the resize |
| 11 | Your money adds up | One list (the cart) feeds everything; the worked example: $44.65, 10% off, plus 15% GST = $46.21, $50 paid, $3.79 change | numbers travelling in one line | review and payment totals |
| 12 | Your records are safe | Nothing deleted, daily copies (last 7 kept), safe restore, PIN kept scrambled | a notebook and photocopies | backup status line |
| 13 | Checked again and again | {tests} automatic checks run on every proposed change; a robot used the real app and checked {checks} values while filming the demo | a checklist ticking, a friendly robot | a moment of the robot's run |
| 14 | Honest limits | Windows only; one PC (no shared tills); the card machine is separate; an independent project with no warranty; try it first on a spare PC; not tax or legal advice | a "good to know" sign | - |
| 15 | How to get it | Releases page, download the portable zip, unzip, run; Windows may ask "Windows protected your PC" because the app is new and not signed - only continue if it came from the official link (verify the exact wording and steps on this PC before stating them) | the steps as cards | - |
| 16 | Thanks | Comment with what your shop needs; subscribe. "Thanks for watching. I'm Arsh." Then one line inviting engineers to stay | - | - |
| 17 | For the curious engineers (optional) | C# on .NET Framework 4.8, WinForms, SQLite + Dapper; screens / services / repositories; one source of truth for charges; idempotent migrations; PBKDF2 PIN hashes (no parameters); MSTest, {coverage}% coverage with a {gate}% gate; CI on pull requests; tagged releases with a SHA256 checksum; the demo robot (UI Automation, ffmpeg) | the same pictures with technical labels | a short sequence of the real run |

Each analogy is checked against the real app before the script is approved (for example "one list" = the cart's totals feed
review, payment, receipt, history and reports; the status-bar live total is a separate preview and is not claimed).

## 7. Footage

- Source: `artifacts/demo/20261209-0902/raw.mkv` (1920x1140) located through that run's `timeline.json` line ids; never the
  deleted rehearsals. Its 8/8 stage-coverage checks passed (no other window on screen).
- Zoom: every app moment shows only the area that matters, cropped and scaled to fill the frame, at most about 1.6x so text
  stays sharp; a highlight box (eased in) marks what the narration names; the crop moves smoothly (eased pan) when attention
  moves. No speed change.
- Gaps: if a tour step has no usable footage (for example a clean Settings close-up), the builder lists it; a short extra robot
  recording is made only with the owner's OK, using the existing DemoDriver safety guards (real-data guard, stage coverage,
  demo data folder).

## 8. "Without confusion", made measurable (main chapters 0-16)

- **Plain words:** these may not appear in narration or on-screen text unless that chapter first explains them in everyday
  words: database, SQLite, Dapper, migration, idempotent, hash, PBKDF2, encryption, unit test, coverage, CI, pull request,
  repository, service, WinForms, .NET, UI Automation, API, GST (explain once as "New Zealand's 15% sales tax"). Chapter 17
  may use technical words.
- **Readable:** narration at or below school grade 7 (Flesch-Kincaid, computed); sentences at most 20 words, average at most
  14; speech at most 155 words a minute per chapter and overall (speech only, voice never slower than 0.82), at most 140 including pauses; a single line above 170 is a warning (ruling R-Y5, 2026-12-11).
- **One idea per scene,** said, shown, repeated in a few words.
- **Movement:** ffmpeg `freezedetect` (default noise, d=4) reports no still stretch of 4 s or more on the finished video.
- **Hook:** the first 15 seconds show a problem every shop worker recognises before the app is named.
- **Viewer panel:** fresh read-only reviewers, each one viewer - a pizza shop owner with low tech confidence; a teenager who
  skims; a viewer whose first language is not English; an older viewer; a software engineer - read the script and contact
  sheets and list every confusing or untrue point. Every point is answered (fixed, or shown not to apply) before the owner
  watches. A sixth reviewer checks only frames for alignment and finish.

## 9. Polish: every frame and every sound (owner rule: perfectly aligned, never messy)

Adopt the Aether design section 8 rules as written, measured in the rendered pages and the finished file, each with a test
that proves it catches a deliberate break: one 1920x1080 grid with an 8 px spacing scale and a 96 px safe area; shared edges
exact, centring within 1 px, the same element in the same place across scenes; no overflow, clipping or overlap, 16 px text
padding; one font family, a fixed size scale, nothing under 32 px except small tags (24), at most 40 characters a line on
screen, no single-word last lines; text contrast at least 4.5:1; eased motion only, entrances 300-700 ms, nothing moves while
its text is read, no flicker under 10 frames, picture changes on its spoken line within one frame; loudness about -14 LUFS,
true peak at most -1 dBTP, music at least 18 dB under the voice, short fades at joins; spell-checked words with one spelling;
captions at most two lines of 42 characters, at least 1 s each, in the captions file only (not burned in). The builder views
every scene's last frame, both contact sheets and the thumbnail at full size and at 168x94.

## 10. Voice, music, tools

- **Voice:** Kokoro v1.0 through kokoro-onnx, voice `am_michael` (owner's choice, from the Aether sample), run offline from the
  existing hash-checked model and environment in the Aether folder (read-only reuse; no new downloads). The licence record
  `C:\Users\vhora\Aether\.ci-results\interview\youtube\voice-licence.md` applies; the description says the narration is a
  computer voice. The pipeline also accepts the owner's own recordings (one file per line id) as a drop-in.
- **Music:** a quiet track with a public-domain (CC0) or YouTube-safe licence, recorded beside the build with its source;
  switchable off; a no-music version is also built.
- **Tools:** the Aether `yt-env` (Playwright, Edge) and `voice-env`, reused read-only; ffmpeg 9.1 already installed. The
  Pizza Express pipeline lives in this repo under `tools/youtube/` on the local branch `feat/demo-video` (not pushed), shares
  no code with the product, and keeps its outputs under `artifacts/youtube/<timestamp>/` (git-ignored).

## 11. Deliverables (for the owner to upload)

`PizzaExpress-explained-for-everyone.mp4` (with music) and a no-music version; captions (`.srt` and `.vtt`); `chapters.txt`;
`title.txt` (under 70 characters, no clickbait, names it as an independent free app); `description.txt` (what it is, the
"not connected to the PizzaExpress restaurants" line, the download link, requirements, limits and no warranty, the computer
voice note, music credit if the licence asks, chapters); `thumbnail.png` (1280x720, readable at 168x94); `narration-script.md`;
two contact sheets; `facts-check.txt`; build logs.

## 12. Protected details

Nothing from the hiring work's never-list: no source code on screen, no class or file names in chapters 0-16, no exact
promo/discount/rounding rules beyond the results shown, no security parameters, no internals of how order IDs or the robot
work beyond chapter 17's one-line summaries. No real data, paths, usernames or emails.

## 13. Decided here and left to the builder

Decided by Claude (owner may override): audience and next step (section 2); approach A; cast names Mia and Sam; the
disclaimer; the 30-minute cap with an expected 15-25 minutes; reuse of Aether environments; footage zoom limit; facts from the
release (867 tests). Left to the builder: exact wording within sections 6 and 8, scene art, music track choice, crop
rectangles, and the code structure of `tools/youtube/`.

Owner checks after the build: watch it; confirm Michael's voice; decide whether to keep the name long term.

## 14. Answers to the builder check (2026-12-10; Claude's calls unless marked)

- **Script first, footage cut to fit.** The narration is written first; clips are cut to fit it. Allowed: jump cuts at
  clean moments inside a line's range, reusing a clip in two chapters, a drawn picture beside a clip, and a slow eased pan,
  zoom or moving highlight on a held frame (these keep the 4-second movement rule). Not allowed: slow motion or speed-up.
  The pipeline adds clip compositing (Aether's renderer has none): a scene page can embed a pre-cut, pre-cropped clip.
- **Missing footage:** drawn mock-ups are allowed when clearly labelled "illustration" and never tagged "real app".
  Known gaps: the red stale-backup warning, the backup list/restore, a wrong PIN. Narration about backups says "it keeps the
  last 7 days" while the demo screen shows "1 kept" (a fresh demo shop has one day); the line explains that.
  A new robot recording happens only if the owner says yes (owner question, asked 2026-12-10).
- **Footage vs the release:** the filmed build is v2.82.0 plus a demo-only data-folder setting with no visible change on any
  shown screen, so the shots stand; the numbers come from the v2.82.0 release (867 tests).
- **No script stop:** the build runs straight through, guarded by the measured checks and the viewer panel; because the
  video is generated from the script, wording changes after the owner watches are a cheap re-render.
- **Names:** cast is Mia (staff, drawn), Sam (the card customer: the footage shows "Sam Quick"), and Arsh (owner and
  narrator, who says "for this demo I'm the first customer", matching "Arsh Demo" on screen). Seeded names stay as background.
- **GitHub link:** the public releases address (it contains the GitHub account name) may appear on the "how to get it" card
  and in the description; the privacy rule is about the Windows username and personal details.
- **Windows warning:** the released app is not downloaded or launched for this video (launching it would create the real
  data folder). The card says "Windows may show a blue 'Windows protected your PC' message; choose More info, then Run
  anyway - only for a file from the official releases page."

## 15. Perfection, extended (owner, 2026-12-10: "make sure about the perfection in the whole video, for example alignments of
the text and all the possible things")

Every rule below is measured by the build where a machine can measure it, has a test that proves it catches a deliberate
break, and refuses the build when it fails; the rest is checked by eye by the frames reviewer and by Claude before the owner
sees anything. Section 9 still applies in full.

- **Text alignment, every frame:** text boxes measured in the rendered page on every frame (not just the last one): shared
  left edges equal, centred text centred within 1 px, baselines of side-by-side labels equal, equal gaps in lists and grids,
  nothing outside the safe area, no orphan words, no text touching a box edge (16 px minimum).
- **Footage polish:** a crop never cuts through a word, a button or a field; zoom levels come from a small fixed set so the
  app does not change size randomly; highlight boxes line up with the real control's edges within 2 px (measured on the
  frame); the cursor is never hidden behind a highlight; pans and zooms are eased, never jerky.
- **Consistency:** one word for one thing everywhere (for example "cart", "order", "receipt", "sales tax (GST)"), one colour
  per character and per meaning, one style each for headings, labels, tags and highlights, the same element in the same
  place across scenes, the same transition style throughout.
- **Voice polish:** a pronunciation list checked by listening tests on the rendered WAVs (Arsh, GST, PIN, PIZZA10, Kokoro's
  reading of prices like "$46.21" and of "1000 by 640"); numbers and prices written so they are spoken naturally; no clipped
  starts or ends; even pauses between lines; one consistent pace.
- **Captions polish:** captions match the spoken words exactly (spelling, numbers, punctuation), split at natural phrase
  breaks, never cover anything important (they are a separate file), timed within 100 ms of the speech.
- **Sound polish:** one loudness for the whole video (about -14 LUFS), no clicks or pops at joins, music fades in and out,
  music always at least 18 dB under the voice, no silence longer than 2 s without movement on screen.
- **Picture polish:** no flicker, no frame where an element pops in without easing, no half-drawn frame, colours identical
  from scene to scene, the thumbnail readable at 168x94.
- **Words:** spell-checked against a kept word list; no typos in on-screen text, captions, title or description; one spelling
  style throughout.
- **Final gates:** the viewer panel (section 8) and a separate frames-only reviewer; a final whole-video review by a fresh
  reviewer on the most capable model; then Claude views every chapter's frames (contact sheets per chapter, at full size)
  before telling the owner it is ready. Any failure goes back into the build, not to the owner.

## 16. Approval (2026-12-10)

The owner approved the design and left the open question to Claude: the three missing moments (the red stale-backup
warning, the backup list and restore, a wrong PIN) are drawn illustrations clearly labelled "illustration"; no new robot
recording.
