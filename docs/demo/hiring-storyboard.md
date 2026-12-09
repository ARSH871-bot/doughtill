# Pizza Express NZ POS - "How I built it" Video Storyboard

Single source for the hiring video: look, scenes, cards, narration (also the captions) with what is on screen,
clips of the clean demo recording, diagrams and facts. `tools/DemoDriver --mode hiring` and
`scripts/Make-HiringVideo.ps1` parse the pipe tables below. Plain ASCII only. Binding spec:
`docs/superpowers/specs/2026-12-09-hiring-video-design.md` (owner decisions H1-H5, section 4 sets what may be
explained).

Placeholders: `{version}` is the app version of the build shown (for example 2.82.0), `{tests}` the passing
test count, `{coverage}` the line coverage without a percent sign (for example 96.6), `{gate}` the coverage
gate without a percent sign, `{checks}` the demo run's passed value checks, `{upgrades}` the number of
database upgrades, `{minsize}` the smallest window size (for example 1000x640). All are measured when the
video is composed. Narration writes "{coverage} percent"; cards and diagrams write "{coverage}%". `{minsize}`
never goes into narration.

## Look

| Key | Value |
|---|---|
| brand | #C04000 |
| band | #1A1A1A |
| font | Segoe UI |

## Scenes

| Scene | Title | Target |
|---|---|---|
| 0 | Title | 6 |
| 1 | What it is | 30 |
| 2 | How it fits together | 55 |
| 3 | Money you can trust | 60 |
| 4 | Data that cannot quietly get lost | 55 |
| 5 | Fits every screen | 25 |
| 6 | Quality you can measure | 50 |
| 7 | The demo tested itself | 45 |
| 8 | How I work | 30 |
| 9 | Closing | 8 |

## Cards

| Card | Line | Text |
|---|---|---|
| title | 1 | Pizza Express NZ POS - How I built it |
| title | 2 | Arsh |
| work | 1 | How I work |
| work | 2 | Small versioned releases, tagged in git |
| work | 3 | A changelog entry for every version |
| work | 4 | Release check: {tests} tests, {gate}% coverage gate |
| work | 5 | Demos never touch real data |
| work | 6 | Every number in this video is measured |
| closing | 1 | Thank you - Arsh |
| closing | 2 | Code and the full product demo on request |

## Narration

| ID | Scene | Visual | Text |
|---|---|---|---|
| h0-01 | 0 | card:title | Hi, I'm Arsh. This is how I built Pizza Express. |
| h1-01 | 1 | clip:order | Pizza Express is a till for a pizza shop, a point-of-sale app written in C# for Windows. |
| h1-02 | 1 | clip:card | It takes orders, records cash or card payments, prints receipts and keeps every sale. |
| h1-03 | 1 | clip:endofday | At closing time it runs the reports and the cash-up, all offline on one PC. |
| h1-04 | 1 | clip:history | This is the real app, version {version}, with {tests} tests covering {coverage} percent of the code. |
| h2-01 | 2 | diagram:layers#1 | I built it in layers. At the top are the screens, which take input and show results. |
| h2-02 | 2 | diagram:layers#1 | The screens are built with Windows Forms. I move the rules out of them, into code I can test. |
| h2-03 | 2 | diagram:layers#2 | Below them are the business rules: plain C# services for the cart, the money and checkout. |
| h2-04 | 2 | diagram:layers#2 | A service never touches a screen, so quick automated tests can check the rules: unit tests. |
| h2-05 | 2 | diagram:layers#3 | Storage sits behind a fixed set of calls, an interface called a repository, so tests can use a fake. |
| h2-06 | 2 | diagram:layers#3 | The real one uses Dapper: I write each database query in SQL, and it fills in C# objects. |
| h2-07 | 2 | diagram:layers#4 | At the bottom is one SQLite database file on the PC itself. Nothing needs the internet. |
| h2-08 | 2 | diagram:layers#4 | Each layer has one job, and every tool in this stack is free. |
| h3-01 | 3 | diagram:money#1 | Money must never be wrong, so every charge comes from one place, the cart: one source of truth. |
| h3-02 | 3 | clip:review | When I change a quantity or remove a line, the cart works out all of its totals again, at once. |
| h3-03 | 3 | clip:review | On the review screen, the three totals only show the cart's figures. They do no sums of their own. |
| h3-04 | 3 | clip:promo | A promo code gives a discount, and sales tax, GST, is charged on the discounted price. |
| h3-05 | 3 | clip:promo | The payment is checked against that exact total, and any later change means checking again. |
| h3-06 | 3 | diagram:money#2 | When I submit, the order is saved first, exactly as charged. Only then is a receipt made. |
| h3-07 | 3 | diagram:money#2 | If saving ever fails, the app says so plainly and makes no receipt for it. |
| h3-08 | 3 | diagram:money#3 | Reports never redo old sums. They add up the amounts stored when each sale was made. |
| h3-09 | 3 | clip:report | So the sales report always matches the saved orders, even after a price changes. |
| h4-01 | 4 | diagram:safety#1 | Next, the data. On every start, the app brings its own database up to date. |
| h4-02 | 4 | diagram:safety#1 | Each of the {upgrades} upgrades runs only once, so starting again is harmless. That is idempotent. |
| h4-03 | 4 | clip:backup | It also makes a backup each day, and Settings shows when the last one was made. |
| h4-04 | 4 | diagram:safety#2 | If backups stop, the main screen warns me. Restoring first checks the file is a real database. |
| h4-05 | 4 | clip:void | Mistakes are fixed, not erased. Cancelling a sale needs a reason. |
| h4-06 | 4 | clip:void | The sale stays, marked Voided, with its reason. |
| h4-07 | 4 | clip:removed | Removing an order only hides it. Show removed brings it back into view. |
| h4-08 | 4 | diagram:safety#3 | Voided and removed orders leave the totals, but nothing in the history is ever deleted. |
| h4-09 | 4 | diagram:safety#4 | Staff PINs are never stored as typed, only as a scrambled one-way code: a salted, slow hash. |
| h5-01 | 5 | clip:resize | Shops have all kinds of screens, so here I shrink the window to the smallest size it allows. |
| h5-02 | 5 | clip:resize | The screen rearranges and scrolls, but the action buttons and the toolbar always stay in view. |
| h5-03 | 5 | clip:resize | When Windows scales up a sharp screen, the app scales with it. That is DPI awareness. |
| h6-01 | 6 | diagram:ci#1 | I measure quality, not claim it. Every proposed change, a pull request, is checked automatically. |
| h6-02 | 6 | diagram:ci#2 | GitHub Actions builds the app and runs every test. That is continuous integration. |
| h6-03 | 6 | diagram:ci#3 | It also measures how much code the tests run. Below {gate} percent, it fails: a coverage gate. |
| h6-04 | 6 | diagram:release#1 | Before I ship, one command builds, tests, checks coverage and packages the app: my release check. |
| h6-05 | 6 | diagram:release#2 | A version tag in git, my code's history, builds the release in the cloud and reruns every test. |
| h6-06 | 6 | diagram:release#3 | If anything fails, nothing ships. What ships is one zip that runs without installing. |
| h6-07 | 6 | diagram:release#3 | Next to it sits a fingerprint of the file, a SHA256 checksum, so anyone can check the download. |
| h7-01 | 7 | diagram:robot#1 | The product demo was not recorded by hand. I wrote down every step and the values to expect. |
| h7-02 | 7 | diagram:robot#2 | A robot I built played it on the real app, finding each button as screen readers do: UI Automation. |
| h7-03 | 7 | clip:typing | It moved the real mouse and sent real key presses, at a human pace, while it recorded. |
| h7-04 | 7 | clip:cashup | Across the whole run, it read the screen back and checked the values: {checks} checks, all passed. |
| h7-05 | 7 | diagram:robot#3 | It ran on separate demo data, and a guard checked my real database stayed unchanged. |
| h7-06 | 7 | diagram:robot#3 | If any value had been wrong, the robot would have stopped. So the demo is a test as well. |
| h8-01 | 8 | card:work | How I work: small steps. Each release is marked in git, with a changelog listing what changed. |
| h8-02 | 8 | card:work | Before I ship, the release check must pass: all {tests} tests and the coverage gate. |
| h8-03 | 8 | card:work | Demos never touch real data. They run on their own data, behind a guard. |
| h8-04 | 8 | card:work | And this video too: every number in it comes from a measured result. |
| h9-01 | 9 | card:closing | Thank you for watching. The code and the full product demo are available on request. |

## Clips

Anchors are the `start`/`end` of demo narration lines in `artifacts/demo/20261209-0902/timeline.json`,
optionally shifted by seconds (`s8-01.start+1.4`, `s8-04.start-0.3`) to cut on a clean moment. The demo's own
voice and captions are not used. No clip comes from demo scene 1 (launch and PIN).

| Clip | From | To |
|---|---|---|
| order | s2-03.start | s2-05.end |
| card | s4-08.start | s4-09.start |
| history | s5-01.start | s5-02.end |
| endofday | s6-04.start | s6-06.start |
| review | s3-02.start | s3-04.end |
| promo | s4-02.end | s4-04.end |
| report | s6-01.start | s6-02.end |
| backup | s7-03.start | s7-04.end |
| void | s5-04.end | s5-05.end |
| removed | s5-07.start | s5-07.end |
| resize | s8-01.start+1.4 | s8-03.start+1.4 |
| typing | s4-01.start+2.0 | s4-01.start+8.5 |
| cashup | s6-06.start | s6-06.end |

What each clip shows (checked on frames of the raw capture):

- order: toppings ticked on a large pizza; the live total in the status bar follows each tick.
- card: the second customer's payment is recorded as Credit Card with a typed reference; amount paid and
  change fill in. (The app records the tender and a reference; it does not process cards.)
- history: Order History opens with every sale; a search narrows the list; View Details shows the stored
  amounts (under the "real app" line).
- endofday: End of Day opens with today's totals, voids and discounts, and the cash-up panel.
- review: on the review screen a quantity goes 2 -> 3 -> 2 and a line is removed; the three totals follow.
- promo: the payment screen with PIZZA10 applied and the lower amount due; cash is chosen, too little is
  entered and the app refuses it.
- report: the Sales Report with orders, revenue, GST, average order, payment split and top items.
- backup: Settings with the backup and restore buttons and the "Last backup" status line.
- void: the Void Order dialog needs a reason (its button stays grey until one is chosen); the order turns
  Voided and its details show the reason and the time. Ends before the Remove step (which asks the PIN).
- removed: Show removed is ticked and the removed order reappears, greyed.
- resize: the restored window shrinks to its minimum, the content scrolls down and back, the action bar and
  toolbar stay visible. It starts 1.4 s into s8-01, after the Windows restore animation has settled (a
  see-through ghost window at +0.9 to +1.2 s), and ends 1.4 s into s8-03, while the pointer rests on the
  toppings, before it moves over the buttons (tooltips from about +1.9 s) and before the maximize animation;
  the last frame is held under the rest of the narration.
- typing: an empty checkout form; the first name, last name and street address are typed. It starts 2.0 s
  into s4-01 (before the first click) and ends 8.5 s in, on the finished "20 Example Street", before the
  city is typed (cutting at the narration length would stop mid-word).
- cashup: the counted cash is typed into the cash-up and the over/short result ("Short $0.50") appears. It
  ends at s6-06.end, before the note, the save and the Z-report print preview, so it is safe for any voice
  (a longer line holds the "Short $0.50" frame).

## Diagrams

Grid: 6 columns x 4 rows. Cell is `col,row` or `col,row,span`. An arrow goes from `Id` to `Target`.

| Diagram | Step | Kind | Id | Cell | Text | Target |
|---|---|---|---|---|---|---|
| layers | 1 | box | screens | 2,1,2 | Screens |  |
| layers | 1 | chip | forms | 4,1,2 | Windows Forms |  |
| layers | 2 | box | rules | 2,2,2 | Business rules |  |
| layers | 2 | chip | csharp | 4,2,2 | C# and MSTest |  |
| layers | 2 | arrow | screens |  |  | rules |
| layers | 3 | box | storage | 2,3,2 | Storage |  |
| layers | 3 | chip | dapper | 4,3,2 | Dapper |  |
| layers | 3 | arrow | rules |  |  | storage |
| layers | 4 | box | database | 2,4,2 | Local database |  |
| layers | 4 | chip | sqlite | 4,4,2 | SQLite |  |
| layers | 4 | arrow | storage |  |  | database |
| money | 1 | heading | head | 1,1,6 | One source of truth for every charge |  |
| money | 1 | box | cart | 1,2,2 | Cart totals |  |
| money | 1 | chip | cartuse | 1,3,2 | Review and payment |  |
| money | 2 | box | saved | 3,2,2 | Saved order |  |
| money | 2 | chip | saveduse | 3,3,2 | Receipt and history |  |
| money | 2 | arrow | cart |  |  | saved |
| money | 3 | box | reports | 5,2,2 | Reports |  |
| money | 3 | chip | reportsuse | 5,3,2 | Sales and end of day |  |
| money | 3 | arrow | saved |  |  | reports |
| safety | 1 | heading | head | 1,1,6 | Data that cannot quietly get lost |  |
| safety | 1 | box | upgrades | 1,2,2 | Safe upgrades |  |
| safety | 2 | box | backups | 3,2,2 | Daily backups |  |
| safety | 2 | box | restore | 5,2,2 | Checked restore |  |
| safety | 3 | box | voids | 1,3,2 | Voids keep a reason |  |
| safety | 3 | box | removed | 3,3,2 | Hidden, never deleted |  |
| safety | 4 | box | pins | 5,3,2 | Hashed staff PINs |  |
| ci | 1 | heading | head | 1,1,6 | On every pull request |  |
| ci | 1 | box | change | 1,2,2 | Pull request |  |
| ci | 1 | chip | proposed | 1,3,2 | Every proposed change |  |
| ci | 2 | box | build | 3,2,2 | Build and test |  |
| ci | 2 | chip | actions | 3,3,2 | GitHub Actions |  |
| ci | 2 | arrow | change |  |  | build |
| ci | 3 | box | gate | 5,2,2 | Coverage gate |  |
| ci | 3 | chip | below | 5,3,2 | Fails below {gate}% |  |
| ci | 3 | arrow | build |  |  | gate |
| release | 1 | heading | head | 1,1,6 | How I ship |  |
| release | 1 | box | check | 1,2,2 | Release check |  |
| release | 1 | chip | counts | 1,3,2 | {tests} tests, {coverage}% covered |  |
| release | 2 | box | tag | 3,2,2 | Version tag |  |
| release | 2 | chip | again | 3,3,2 | Tests run again |  |
| release | 2 | arrow | check |  |  | tag |
| release | 3 | box | zip | 5,2,2 | Portable zip |  |
| release | 3 | chip | checksum | 5,3,2 | SHA256 checksum |  |
| release | 3 | arrow | tag |  |  | zip |
| robot | 1 | heading | head | 1,1,6 | The demo tested itself |  |
| robot | 1 | box | storyboard | 1,2,2 | Storyboard |  |
| robot | 1 | chip | expected | 1,3,2 | Expected values |  |
| robot | 2 | box | robot | 3,2,2 | Robot |  |
| robot | 2 | chip | checked | 3,3,2 | {checks} values checked |  |
| robot | 2 | arrow | storyboard |  |  | robot |
| robot | 3 | box | app | 5,2,2 | Real app |  |
| robot | 3 | chip | demodata | 5,3,2 | Demo data only |  |
| robot | 3 | arrow | robot |  |  | app |

## Facts

`measured` keys are filled in at compose time (the Source says where they are measured). Every `claim` row is a
statement the video makes; its Source is the code or document it was checked against on 2026-12-09. The
Source column is for reviewers only and never appears in the video.

| Key | Kind | Source |
|---|---|---|
| version | measured | the recorded build: app window title in the demo run's driver.log ("main window found: ... v2.82.0.0", every launch the same). Compose refuses when the Release exe's file version differs, so every fact describes the build on screen |
| tests | measured | newest TestResults/validate-*/summary.txt, which must have all 8 steps PASS and name the package of the recorded version (PizzaExpress-2.82.0-portable.zip); tests-debug passed count. Refused when the package version differs |
| coverage | measured | same summary.txt (same refusal), coverage-gate line rate |
| gate | measured | same summary.txt (same refusal), gate; build-and-test.yml MinLineRate 0.75 |
| checks | measured | artifacts/demo/20261209-0902/driver.log, last "assertions so far: N PASS, 0 FAIL"; it counts the whole run: 16 of the 105 (seed1-8 amount due and change) ran in the unrecorded seed pass, so h7-04 says "Across the whole run" |
| upgrades | measured | number of Migration entries in Infrastructure/DatabaseMigrator.cs; refused unless AssemblyInfo.cs carries the recorded version and the Release exe holds the same upgrade names |
| minsize | measured | MinimumSize in Form1.Layout.cs (ScaleToDpi(1000), ScaleToDpi(640)); refused unless AssemblyInfo.cs carries the recorded version; not used in the text today |
| what_it_is | claim | README and CHANGELOG: orders, recorded cash/card payments (payment method + reference only, no card processing: CLAUDE.md "Non-cash checkout uses a reference/promo field only"), receipts, history, sales report, end of day with cash-up; demo footage 20261209-0902 |
| stack | claim | WindowsFormsApplication3.csproj (net48, Windows Forms, Dapper, System.Data.SQLite); PizzaExpress.Tests.csproj (MSTest); .github/workflows (GitHub Actions) |
| free_stack | claim | CLAUDE.md "zero-budget, no paid tools/services"; all packages and tools above are free |
| offline | claim | no HttpClient, WebClient, WebRequest or TcpClient anywhere under WindowsFormsApplication3; data in one local SQLite file (DatabaseMigrator.Run, orders.db in the data folder) |
| real_footage | claim | artifacts/demo/20261209-0902: timeline.json "recorded": true, raw.mkv, verdict.txt "RUN GOOD" |
| layers | claim | CLAUDE.md Architecture (Forms, Services, Models, Infrastructure); no System.Windows.Forms or MessageBox in WindowsFormsApplication3/Services |
| repository_fake | claim | OrderHistoryForm and EndOfDayForm take IOrderRepository; 5 test files use Substitute.For IOrderRepository |
| dapper_sql | claim | OrderRepository.cs: plain SQL strings run with Dapper Query/Execute into model objects |
| cart_truth | claim | "every charge comes from one place, the cart" and "the three totals only show the cart's figures": Form1.cs Pay (amount due = GetTotals(promo).Total) and Submit (payment re-checked against GetTotals, comment "Money comes from the cart only"; the saved order is assembled from the cart's lines and the cart's discount); RefreshReviewTotals fills the three review boxes from GetTotals only; CLAUDE.md v2.77.0 "Review boxes are display-only". Interview note: the status-bar "Live total (incl. GST)" is NOT from the cart: ComputeLiveTotal previews the cart plus the not-yet-added on-screen selection through LiveTotalService, a separate calculation that ignores a promo. That is why the video says "every charge", never "every total", and never mentions the live total |
| cart_retotals | claim | CLAUDE.md v2.77.0 (Review-tab edits call OnReviewCartEdited, which re-totals); demo checks scene3.inc*/remove* PASS |
| gst_after_discount | claim | MoneyTruthService.Calculate: net = subtotal - discount, GST on net (result only; the rounding is not explained) |
| payment_recheck | claim | Form1.cs btnSubmitOrder_Click: validated total must equal the cart total, else "Payment Changed"; demo footage shows a short payment refused |
| saved_first | claim | Form1.cs btnSubmitOrder_Click: repository Save first, receipt after; a failed save shows "Order Not Saved" and no receipt |
| stored_as_charged | claim | OrderRecordMapper.cs: Tax = order.Tax, Total = order.AmountDue, Discount stored with the order |
| reports_sum_stored | claim | OrderRepository.cs summaries: SUM(Total), SUM(Tax) of stored Active rows; voided and removed rows excluded |
| upgrades_on_start | claim | Program.InitializeDataStore runs DatabaseMigrator.Run at start; ApplyIfNotRun records each migration in its history table and skips it next time |
| daily_backup | claim | Program.cs calls DatabaseBackupService.RunAutoBackup at start; it copies once per day |
| backup_warning | claim | Form1.cs adds a red status-bar warning when GetBackupStatus(...).IsStale; SettingsForm shows the status line (footage "Last backup: today") |
| restore_check | claim | DatabaseBackupService.RestoreFrom refuses a file without the SQLite header (IsSqliteDatabase) and saves a pre-restore copy |
| void_reason | claim | OrderHistoryForm: void and remove ask ReasonPrompt first; ReasonDialog OK stays disabled until a reason is chosen; OrderRepository stores Status, StatusReason, StatusChangedAt |
| never_deleted | claim | no UI code calls IOrderRepository.Delete (grep); Remove sets Status Removed, hidden unless Show removed |
| pins_hashed | claim | PinSecurity.cs: random salt per PIN, slow key-derivation (one-way) hash; no parameters are stated in the video. Interview note: a legacy plaintext PIN is upgraded on its next successful login or Settings save |
| dpi_aware | claim | app.manifest dpiAware true; Form1.Designer.cs AutoScaleMode.Dpi; demo checks scene8.minSize and scene8.visible PASS |
| ci | claim | .github/workflows/build-and-test.yml: on pull_request and push to master/main (diagram chip "Every proposed change"); build, all tests (no count claimed for CI), coverage check fails below 0.75 (Check-Coverage.ps1 exit 1; gate since v2.27.0, 347e1f5) |
| release_check | claim | scripts/Validate-Release.ps1: one command, steps build-debug, build-release, tests-debug, coverage-gate, tests-release, package, package-smoke, screenshots |
| release_on_tag | claim | .github/workflows/release.yml: on tags v*.*.* ("marking the version in git"); Release build, tests must pass (since v2.2.0, 29d0415), package, smoke test, publish zip + .sha256 |
| portable_sha256 | claim | scripts/Package-PortableRelease.ps1 writes the .sha256 file; PORTABLE-README "No installer or elevated permissions required" |
| robot_input | claim | tools/DemoDriver: UIAutomationClient references (Ui.cs); Input.cs SendInput moves the real mouse pointer and sends key presses (no physical keyboard) |
| uia_screen_readers | claim | UI Automation (UIAutomationClient) is the Windows accessibility framework that screen readers such as Narrator use; the robot finds controls through it (Ui.cs) |
| robot_stops | claim | tools/DemoDriver/Log.cs AssertThat throws DriverFailure on a failed check, which ends the run |
| real_db_guard | claim | 20261209-0902/driver.log "DEMO DATA pre-check PASS ... REAL DB is unchanged" and "REAL DB unchanged" at the end; demo used its own data folder |
| tags_changelog | claim | "Each release is marked in git": all 52 published GitHub Releases (gh release list) have their tag. git tag --list v* has 67 tags from v1.0.0 to v2.80.0, but not every version: 26 CHANGELOG versions before 2.81.0 have no tag (2.5.0, 2.8.0-2.20.0, 2.34.0-2.44.0; version bumps that were never released), and 15 tags have no published Release. CHANGELOG.md has a dated entry for every version incl. v2.81.0 and v2.82.0 (not tagged yet) |
| release_gate | claim | Current practice, not a history: scripts/Validate-Release.ps1 (added 2026-12-08, 28cd168) is the one-command release check; it passed for 2.82.0 (TestResults/validate-v2.82 and validate-20261209-014446/summary.txt, all 8 steps PASS, 875 tests, coverage 96.6% vs 75%). release.yml re-runs the tests on every tag (since v2.2.0); build-and-test.yml holds the coverage gate (since v2.27.0). No published release is claimed to have had the measured test count |
| numbers_measured | claim | spec section 7 and plan Global Constraints: Make-HiringVideo.ps1 fills every number from these measured facts and refuses to build when one cannot be measured or comes from another build than the recorded one; re-verify against the run's facts-check.txt (ALL PASS) |

## Notes

- "Version {version}" is the build shown in the footage (read from the demo run's window title, cross-checked
  against the Release exe, the validation summary and the source). The video never says it was released or published.
- Tests are not claimed to stay away from real data (one unit test opens the default data folder); only the
  demo is, because its guard proved it.
- Diagram texts are short labels; the narration names each diagram, so the 4-row diagram (layers) has no heading row.
- Scene 6 uses two diagrams, `ci` (on every pull request) and `release` (how I ship), each with a heading and
  its chips directly under its boxes, so the two flows read as two. This build's measured counts ({tests},
  {coverage}) sit only on the release side: CI on GitHub has not yet run this build (2.81/2.82 are unpushed).
