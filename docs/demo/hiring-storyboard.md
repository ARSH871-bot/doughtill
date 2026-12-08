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
| h1-01 | 1 | clip:order | Pizza Express is a point-of-sale app for a pizza shop, written in C# for Windows. |
| h1-02 | 1 | clip:card | It takes orders and payments by cash or card, and prints the receipts. |
| h1-03 | 1 | clip:history | Every sale is saved in its history, which I can search, reprint and correct. |
| h1-04 | 1 | clip:endofday | At closing time it runs the reports and the cash-up, all offline on one PC. |
| h1-05 | 1 | clip:endofday | This is the real app, version {version}, with {tests} automated tests behind it. |
| h2-01 | 2 | diagram:layers#1 | I built it in layers. At the top are the screens, which take input and show results. |
| h2-02 | 2 | diagram:layers#1 | The screens are Windows Forms. I move the rules out of them, into code I can test. |
| h2-03 | 2 | diagram:layers#2 | Below them are the business rules: plain C# services for the cart, the money and checkout. |
| h2-04 | 2 | diagram:layers#2 | A service never touches a screen, so MSTest can check each rule quickly. Those are unit tests. |
| h2-05 | 2 | diagram:layers#3 | Storage sits behind a small interface called a repository, so a test can swap in a fake. |
| h2-06 | 2 | diagram:layers#3 | The real one uses Dapper, a light library that turns plain SQL results into C# objects. |
| h2-07 | 2 | diagram:layers#4 | At the bottom is one SQLite database file on the PC itself. Nothing needs the internet. |
| h2-08 | 2 | diagram:layers#4 | Each layer has one job, and every tool in this stack is free. |
| h3-01 | 3 | diagram:money#1 | Money is where a till must never be wrong, so the cart is the one source of truth. |
| h3-02 | 3 | clip:review | When I change a quantity or remove a line, the cart works out all of its totals again, at once. |
| h3-03 | 3 | clip:review | The review screen only displays the cart's totals. It never does any sums of its own. |
| h3-04 | 3 | clip:promo | At payment, a promo code gives a discount, and GST is charged on the discounted price. |
| h3-05 | 3 | clip:promo | The payment is checked against that exact total, and any later change means checking again. |
| h3-06 | 3 | diagram:money#2 | When I submit, the order is saved first, exactly as charged. Only then is a receipt made. |
| h3-07 | 3 | diagram:money#2 | If saving ever fails, the app says so plainly and makes no receipt for it. |
| h3-08 | 3 | diagram:money#3 | Reports never redo old sums. They add up the amounts stored when each sale was made. |
| h3-09 | 3 | clip:report | So the sales report always matches the saved orders, even after a price changes. |
| h4-01 | 4 | diagram:safety#1 | Next, the data. On every start, the app brings its own database up to date. |
| h4-02 | 4 | diagram:safety#1 | Each of the {upgrades} upgrades runs only once, so starting again is harmless. That is idempotent. |
| h4-03 | 4 | clip:backup | It also makes a backup each day, and Settings shows when the last one was made. |
| h4-04 | 4 | diagram:safety#2 | If backups stop, the main screen warns me. A restore first checks the file is a real database. |
| h4-05 | 4 | clip:void | Mistakes are fixed, not erased. A void needs a reason. |
| h4-06 | 4 | clip:void | The order stays, marked Voided, and its details keep the reason. |
| h4-07 | 4 | clip:removed | Removing an order only hides it. Show removed brings it back. |
| h4-08 | 4 | diagram:safety#3 | Voided and removed orders leave the totals, but nothing in the history is ever deleted. |
| h4-09 | 4 | diagram:safety#4 | And staff PINs are never stored as typed, only as a salted, slow hash. |
| h5-01 | 5 | clip:resize | Shops have all kinds of screens, so here I shrink the window to the smallest size it allows. |
| h5-02 | 5 | clip:resize | The layout reflows and scrolls, but the action buttons and the toolbar always stay in view. |
| h5-03 | 5 | clip:resize | When Windows scales up a sharp screen, the app scales with it. That is DPI awareness. |
| h6-01 | 6 | diagram:quality#1 | I measure quality, not claim it. Each pull request and main-branch push runs on GitHub Actions. |
| h6-02 | 6 | diagram:quality#2 | It builds the app and runs all {tests} automated tests. That is continuous integration. |
| h6-03 | 6 | diagram:quality#3 | The tests cover {coverage} percent of the code, and the build fails below {gate} percent. |
| h6-04 | 6 | diagram:quality#4 | Before a release, one command builds, tests, checks coverage, and packages the app. |
| h6-05 | 6 | diagram:quality#5 | Pushing a version tag builds the release in the cloud and runs every test again. |
| h6-06 | 6 | diagram:quality#6 | If anything fails, nothing ships. The result is a portable zip that needs no installer. |
| h6-07 | 6 | diagram:quality#6 | Next to it sits a fingerprint of the file, a SHA256 checksum, so anyone can check the download. |
| h7-01 | 7 | diagram:robot#1 | The product demo was not recorded by hand. I wrote down every step and the values to expect. |
| h7-02 | 7 | diagram:robot#2 | Then a robot I built played it on the real app, finding each button through UI Automation. |
| h7-03 | 7 | clip:typing | It moved the real mouse and typed on the real keyboard, at a human pace, while it recorded. |
| h7-04 | 7 | clip:cashup | As it went, it read the screen back and checked the values: {checks} checks, all passed. |
| h7-05 | 7 | diagram:robot#3 | It ran on separate demo data, and a guard checked my real database stayed unchanged. |
| h7-06 | 7 | diagram:robot#3 | If any value had been wrong, the robot would have stopped. So the demo is a test as well. |
| h8-01 | 8 | card:work | How I work: in small steps. Each release is a version, tagged in git, with a changelog entry. |
| h8-02 | 8 | card:work | A release goes out only when the release check passes: all {tests} tests and the coverage gate. |
| h8-03 | 8 | card:work | Demos never touch real data. They run on their own data, behind a guard. |
| h8-04 | 8 | card:work | And this video follows the same rule: every number in it comes from a measured result. |
| h9-01 | 9 | card:closing | Thank you for watching. The code and the full product demo are available on request. |

## Clips

Anchors are the `start`/`end` of demo narration lines in `artifacts/demo/20261209-0902/timeline.json`. The
demo's own voice and captions are not used. No clip comes from demo scene 1 (launch and PIN).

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
| resize | s8-01.start | s8-04.end |
| typing | s4-01.start | s4-01.end |
| cashup | s6-06.start | s6-07.end |

What each clip shows (checked on frames of the raw capture):

- order: toppings ticked on a large pizza; the live total in the status bar follows each tick.
- card: the second customer pays by Credit Card with a typed reference; amount paid and change fill in.
- history: Order History opens with every sale; a search narrows the list; View Details opens.
- endofday: End of Day opens with today's totals, voids and discounts, and the cash-up panel.
- review: on the review screen a quantity goes 2 -> 3 -> 2 and a line is removed; the three totals follow.
- promo: the payment screen with PIZZA10 applied and the lower amount due; cash is chosen, too little is
  entered and the app refuses it.
- report: the Sales Report with orders, revenue, GST, average order, payment split and top items.
- backup: Settings with the backup and restore buttons and the "Last backup" status line.
- void: the Void Order dialog needs a reason (its button stays grey until one is chosen); the order turns
  Voided and its details show the reason and the time. Ends before the Remove step (which asks the PIN).
- removed: Show removed is ticked and the removed order reappears, greyed.
- resize: the window shrinks to its minimum, the content scrolls, the action bar and toolbar stay visible,
  then the window is maximized again.
- typing: the customer's name and address are typed into the checkout form.
- cashup: the counted cash is typed into the cash-up, the over/short result appears, then a note is typed.
  The line over it lasts about 8.5 s, so the clip is cut long before the cash-up is saved (about 10 s in).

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
| money | 1 | heading | head | 1,1,6 | One source of truth for money |  |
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
| quality | 1 | box | push | 1,1,2 | Push or pull request |  |
| quality | 1 | chip | ci | 1,2,2 | GitHub Actions |  |
| quality | 2 | box | build | 3,1,2 | Build and test |  |
| quality | 2 | chip | tests | 3,2,2 | {tests} tests |  |
| quality | 2 | arrow | push |  |  | build |
| quality | 3 | box | gate | 5,1,2 | Coverage gate |  |
| quality | 3 | chip | coverage | 5,2,2 | {coverage}% (gate {gate}%) |  |
| quality | 3 | arrow | build |  |  | gate |
| quality | 4 | box | check | 1,3,2 | Release check |  |
| quality | 4 | chip | onecommand | 1,4,2 | One command |  |
| quality | 5 | box | tag | 3,3,2 | Version tag |  |
| quality | 5 | chip | again | 3,4,2 | Tests run again |  |
| quality | 5 | arrow | check |  |  | tag |
| quality | 6 | box | zip | 5,3,2 | Portable zip |  |
| quality | 6 | chip | checksum | 5,4,2 | SHA256 checksum |  |
| quality | 6 | arrow | tag |  |  | zip |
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
| version | measured | file version of the app exe that was recorded (2.82.0, AssemblyInfo.cs AssemblyFileVersion) |
| tests | measured | newest all-PASS TestResults/validate-*/summary.txt, tests-debug passed count |
| coverage | measured | same summary.txt, coverage-gate line rate |
| gate | measured | same summary.txt gate; build-and-test.yml MinLineRate 0.75 |
| checks | measured | artifacts/demo/20261209-0902/driver.log, last "assertions so far: N PASS, 0 FAIL" |
| upgrades | measured | number of Migration entries in Infrastructure/DatabaseMigrator.cs |
| minsize | measured | MinimumSize in Form1.Layout.cs (ScaleToDpi(1000), ScaleToDpi(640)); not used in the text today |
| what_it_is | claim | README and CHANGELOG: orders, card/cash payment, receipts, history, sales report, end of day with cash-up; demo footage 20261209-0902 |
| stack | claim | WindowsFormsApplication3.csproj (net48, Windows Forms, Dapper, System.Data.SQLite); PizzaExpress.Tests.csproj (MSTest); .github/workflows (GitHub Actions) |
| free_stack | claim | CLAUDE.md "zero-budget, no paid tools/services"; all packages and tools above are free |
| offline | claim | no HttpClient, WebClient, WebRequest or TcpClient anywhere under WindowsFormsApplication3; data in one local SQLite file (DatabaseMigrator.Run, orders.db in the data folder) |
| real_footage | claim | artifacts/demo/20261209-0902: timeline.json "recorded": true, raw.mkv, verdict.txt "RUN GOOD" |
| layers | claim | CLAUDE.md Architecture (Forms, Services, Models, Infrastructure); no System.Windows.Forms or MessageBox in WindowsFormsApplication3/Services |
| repository_fake | claim | OrderHistoryForm and EndOfDayForm take IOrderRepository; 5 test files use Substitute.For IOrderRepository |
| dapper_sql | claim | OrderRepository.cs: plain SQL strings run with Dapper Query/Execute into model objects |
| cart_truth | claim | Form1.cs Pay and Submit take money only from the cart (GetTotals, comment "Money comes from the cart only"); RefreshReviewTotals fills the review boxes from GetTotals only; CLAUDE.md v2.77.0 "Review boxes are display-only" |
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
| pins_hashed | claim | PinSecurity.cs: random salt per PIN, slow key-derivation hash; no parameters are stated in the video |
| dpi_aware | claim | app.manifest dpiAware true; Form1.Designer.cs AutoScaleMode.Dpi; demo checks scene8.minSize and scene8.visible PASS |
| ci | claim | .github/workflows/build-and-test.yml: on push and pull_request to master/main; build, tests, coverage check fails below 0.75 |
| release_check | claim | scripts/Validate-Release.ps1: one command, steps build-debug, build-release, tests-debug, coverage-gate, tests-release, package, package-smoke, screenshots |
| release_on_tag | claim | .github/workflows/release.yml: on tags v*.*.*; Release build, tests must pass, package, smoke test, publish zip + .sha256 |
| portable_sha256 | claim | scripts/Package-PortableRelease.ps1 writes the .sha256 file; PORTABLE-README "No installer or elevated permissions required" |
| robot_input | claim | tools/DemoDriver: UIAutomationClient references (Ui.cs), Input.cs SendInput for mouse and keyboard |
| robot_stops | claim | tools/DemoDriver/Log.cs AssertThat throws DriverFailure on a failed check, which ends the run |
| real_db_guard | claim | 20261209-0902/driver.log "DEMO DATA pre-check PASS ... REAL DB is unchanged" and "REAL DB unchanged" at the end; demo used its own data folder |
| tags_changelog | claim | git tag --list v* (v1.0.0 .. v2.80.0); CHANGELOG.md has a dated entry for every version incl. v2.81.0 and v2.82.0 (not tagged yet) |
| release_gate | claim | release.yml "Run tests (must pass before release)"; CLAUDE.md handoff: each published version passed tests and the coverage gate |
| numbers_measured | claim | spec section 7 and plan Global Constraints: compose fills every number from these measured facts and refuses to build otherwise |

## Notes

- "Version {version}" is the build shown in the footage. The video never says it was released or published.
- Tests are not claimed to stay away from real data (one unit test opens the default data folder); only the
  demo is, because its guard proved it.
- Diagram texts are short labels; the narration names each diagram, so the 4-row diagrams (layers, quality)
  have no heading row.
