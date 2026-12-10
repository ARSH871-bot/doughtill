"""Tests of the YouTube engine for the Pizza Express explainer (text checks, facts, voice, timeline).

Run with the builder's Python (the yt-env reused from the Aether folder):

    <yt-env python> -I -m unittest discover -s tools/youtube -p "test_*.py" -v

Every refusal and every check has a test that breaks a known-good sample on purpose and expects the break to be named.
The ported parts (syllables, grade, voice cache, edges, timeline, pace, hook) keep the tests of the Aether engine they came from.
"""
import json
import shutil
import subprocess
import sys
import tempfile
import unittest
import unittest.mock
import wave
from array import array
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
sys.path.insert(0, str(HERE))
import facts  # noqa: E402
import textcheck  # noqa: E402
import voice  # noqa: E402
import yt  # noqa: E402

FACTS = {"version": "2.82.0", "tests": "867", "coverage": "96.6", "gate": "75", "checks": "105", "upgrades": "7",
         "minsize": "1000x640", "licence": "MIT", "releases_url": "https://github.com/ARSH871-bot/pizza-ordering-system/releases"}

SAMPLE = """# Sample script (tests only)

## 0 | Hook | 20 s
c0-1 | It is Friday evening and the shop is full. | picture:hook-busy-counter
c0-2 | Paper slips pile up beside the cash register, and one total is wrong. | picture:hook-slips
c0-3 | What if the till did the careful parts for you? | picture:hook-question
c0-4 | Hi, I'm Arsh. This is Pizza Express, a free till application for small family pizza shops. | picture:title-card

## 1 | What it is | 25 s
c1-1 | It runs on one Windows computer in your shop, and it needs no internet. | clip:main-screen
c1-2 | It is free, under the {licence} licence. | picture:licence-card
c1-3 | It is not connected to the PizzaExpress restaurants. | picture:independent

## 2 | Taking payment | 30 s
c2-1 | The government in New Zealand adds a 15% sales tax, and the shop calls it GST. | clip:checkout
<!-- explains: GST -->
c2-2 | With PIZZA10 the total is $46.21. The customer pays $50 and gets $3.79 back. | clip:review-totals
c2-3 | Every one of the {tests} checks passed before this release. | picture:checklist

## 3 | Thanks | 10 s
c3-1 | Thanks for watching. I'm Arsh. | picture:sign-off
c3-2 | Please tell me what your shop needs, and I will read every comment carefully. | picture:comment

## 4 | For the curious engineers | 40 s | engineers
c4-1 | The orders live in SQLite, and the automatic checks run on every single pull request. | picture:tech-title
"""


def problems(text=SAMPLE, facts_=FACTS):
    return textcheck.check_script(textcheck.parse_script(text), facts_)


def broken(old, new, text=SAMPLE):
    assert old in text, old
    return text.replace(old, new, 1)


def has(found, word):
    return any(word in p for p in found)


# ---------------------------------------------------------------- words

class Words(unittest.TestCase):
    def test_syllables_by_hand(self):
        by_hand = {"Arsh": 1, "pizza": 2, "customer": 3, "topping": 2, "receipt": 2, "everyone": 3, "automatic": 4,
                   "total": 2, "completely": 3, "label": 2, "the": 1, "made": 1, "whole": 1, "tested": 2, "used": 1,
                   "people": 2, "little": 2, "register": 3, "discount": 2, "payment": 2, "backup": 2, "free": 1}
        got = {w: textcheck.syllables(w) for w in by_hand}
        self.assertEqual(got, by_hand)

    def test_grade_by_hand(self):
        # 6 words, 6 syllables, 1 sentence: 0.39*6 + 11.8*1 - 15.59 = -1.45
        self.assertAlmostEqual(textcheck.grade("The cat sat on the mat."), -1.45, places=2)
        # 10 words, 10 syllables, 1 sentence: 0.39*10 + 11.8*1 - 15.59 = 0.11
        self.assertAlmostEqual(textcheck.grade("I give Sam a slip with his name on it."), 0.11, places=2)

    def test_sentences_split_on_stops(self):
        self.assertEqual(textcheck.sentences("Hi, I'm Arsh. This is a till! Is it? Yes"),
                         ["Hi, I'm Arsh.", "This is a till!", "Is it?", "Yes"])

    def test_numbers_are_said_in_words(self):
        say = textcheck.say_number
        self.assertEqual(say(867), "eight hundred sixty-seven")
        self.assertEqual(say(34), "thirty-four")
        self.assertEqual(say(13), "thirteen")
        self.assertEqual(say(3), "three")
        self.assertEqual(say(100), "one hundred")
        self.assertEqual(say(1205), "one thousand two hundred five")
        self.assertEqual(say(12000), "twelve thousand")
        with self.assertRaises(facts.Refused):
            say(10 ** 7)


class Spoken(unittest.TestCase):
    def test_spoken_money_and_codes(self):
        said = lambda t: textcheck.spoken(t, FACTS)  # noqa: E731
        self.assertEqual(said("$46.21"), "forty-six dollars and twenty-one cents")
        self.assertEqual(said("PIZZA10"), "pizza ten")
        self.assertEqual(said("GST"), "G S T")
        self.assertEqual(said("Arsh"), textcheck.PRONOUNCE["Arsh"])
        self.assertEqual(said("1000x640"), "one thousand by six hundred forty")

    def test_more_money_and_numbers(self):
        said = lambda t: textcheck.spoken(t, FACTS)  # noqa: E731
        self.assertEqual(said("$44.65"), "forty-four dollars and sixty-five cents")
        self.assertEqual(said("$50"), "fifty dollars")
        self.assertEqual(said("$1"), "one dollar")
        self.assertEqual(said("$1.01"), "one dollar and one cent")
        self.assertEqual(said("$0.50"), "fifty cents")
        self.assertEqual(said("$3.79 change."), "three dollars and seventy-nine cents change.")
        self.assertEqual(said("It costs $46.21."), "It costs forty-six dollars and twenty-one cents.")
        self.assertEqual(said("$1,250"), "one thousand two hundred fifty dollars")
        self.assertEqual(said("10% off, plus 15% GST"), "ten percent off, plus fifteen percent G S T")
        self.assertEqual(said("96.6%"), "ninety-six point six percent")
        self.assertEqual(said("version 2.82.0"), "version two point eight two point zero")
        self.assertEqual(said("1920x1080"), "one thousand nine hundred twenty by one thousand eighty")
        self.assertEqual(said("the last 7 days"), "the last seven days")

    def test_placeholders_are_filled_then_spoken(self):
        self.assertEqual(textcheck.spoken("{tests} checks, {coverage}% covered", FACTS),
                         "eight hundred sixty-seven checks, ninety-six point six percent covered")
        self.assertEqual(textcheck.spoken("a window of {minsize}", FACTS), "a window of one thousand by six hundred forty")
        self.assertFalse(any(c.isdigit() or c in "$%" for c in textcheck.spoken("{tests} {version} {gate}% $9.99", FACTS)))

    def test_the_table_keeps_whole_words_whole(self):
        self.assertEqual(textcheck.spoken("PINNED and Arsh's till", FACTS), "PINNED and %s's till" % textcheck.PRONOUNCE["Arsh"])
        self.assertEqual(textcheck.spoken("Enter your PIN.", FACTS), "Enter your %s." % textcheck.PRONOUNCE["PIN"])

    def test_pronunciation_file_rules(self):
        table = textcheck.load_pronunciation("# comment\n\nGST => G S T\nPIN => pin\n")
        self.assertEqual(table, {"GST": "G S T", "PIN": "pin"})
        with self.assertRaises(facts.Refused):
            textcheck.load_pronunciation("GST => G S T\nGST => gee ess tee\n")
        with self.assertRaises(facts.Refused):
            textcheck.load_pronunciation("GST G S T\n")
        with self.assertRaises(facts.Refused):
            textcheck.load_pronunciation("GST => G \u00e9 T\n")

    def test_the_real_table_is_ascii_and_has_the_checked_words(self):
        text = (HERE / "pronounce.txt").read_text(encoding="ascii")
        table = textcheck.load_pronunciation(text)
        for written in ("Arsh", "GST", "PIN", "PIZZA10", "1000x640", "MIT"):
            self.assertIn(written, table)

    @unittest.skipUnless(voice.VOICE_PYTHON.is_file(), "the voice environment is not on this PC")
    def test_kokoro_reads_the_spoken_forms_as_intended(self):
        # Listen-free check: the phonemes Kokoro will say for the hard written forms (IPA written as \u escapes).
        said = {w: textcheck.spoken(w, FACTS) for w in ("Arsh", "GST", "PIZZA10", "$46.21", "1000x640")}
        ph = voice.phonemes(list(said.values()))
        self.assertEqual(ph[said["Arsh"]], "\u02c8\u0251\u02d0\u0279\u0283")
        self.assertEqual(ph[said["GST"]], "d\u0292\u02c8i\u02d0 \u02c8\u025bs t\u02c8i\u02d0")
        self.assertEqual(ph[said["PIZZA10"]], "p\u02c8i\u02d0ts\u0259 t\u02c8\u025bn")
        self.assertEqual(ph[said["$46.21"]], "f\u02c8\u0254\u02d0\u0279\u027eis\u02c8\u026aks d\u02c8\u0251\u02d0l\u025az \u00e6nd "
                                             "tw\u02c8\u025bntiw\u02c8\u028cn s\u02c8\u025bnts")  # forty-six dollars and twenty-one cents
        self.assertEqual(ph[said["1000x640"]], "w\u02c8\u028cn \u03b8\u02c8a\u028az\u0259nd ba\u026a s\u02c8\u026aks "
                                               "h\u02c8\u028cnd\u0279\u026ad f\u02c8\u0254\u02d0\u0279\u027ei")  # one thousand by six hundred forty


# ---------------------------------------------------------------- facts

SUMMARY = """Release validation summary (2026-12-08 18:28:45)
RepoRoot: C:\\somewhere\\pizza-ordering-system

step             result   seconds  details
build-debug      PASS         3.6
build-release    PASS         3.3
tests-debug      PASS       486.1  tests {tests}/{tests} passed, 0 failed
coverage-gate    PASS         1.5  coverage 96.6% line rate (gate 75%)
tests-release    PASS         466  tests {tests}/{tests} passed, 0 failed
package          PASS         3.8
package-smoke    PASS        10.2  C:\\somewhere\\artifacts\\PizzaExpress-2.82.0-portable.zip
screenshots      PASS         7.7  4 png files in C:\\somewhere\\artifacts\\v2.82-screenshots
"""
DRIVER_LOG = """09:11:41.728 INFO    scenes total: actual 458.3 s
09:11:41.736 INFO    assertions so far: 104 PASS, 0 FAIL
09:11:41.737 INFO    stage coverage checks: 8 PASS
09:11:41.736 INFO    assertions so far: {checks} PASS, {failed} FAIL
09:11:41.742 INFO    DemoDriver exit code 0
"""
MIGRATOR = "\n".join(
    ['    private static readonly IReadOnlyList<Migration> Migrations = new List<Migration>', '    {'] +
    ['        new Migration("%04d_%s", conn => { }),' % (i, n) for i, n in
     enumerate(["AddSettingsTable", "AddOrderStatusAndPin", "AddOrderDiscountFields", "AddPaymentReference", "AddOrderLineNotes",
                "AddOrderStatusAuditAndShopDetails", "AddCashUps"], 1)] +
    ['    };', '    private sealed class Migration', '    {', '        public Migration(string name, Action<IDbConnection> apply)',
     '        { }', '    }']) + "\n"
LAYOUT = """        internal void CapMinimumSizeToWorkingArea(Rectangle area)
        {
            MinimumSize = ScaledForm.FitSize(MinimumSize, area);
        }
        private void BuildResponsiveLayout()
        {
            AutoScroll  = false;
            MinimumSize = new Size(ScaleToDpi(1000), ScaleToDpi(640));
            btnApplyPromo.MinimumSize   = new Size(ScaleToDpi(80), ScaleToDpi(30));
        }
"""
LICENSE = "MIT License\n\nCopyright (c) 2026 ARSH871-bot\n\nPermission is hereby granted, free of charge, to any person obtaining a copy\n"
README = "1. Go to the [Releases page](https://github.com/ARSH871-bot/pizza-ordering-system/releases) and download it.\n"


GIT = shutil.which("git")
REMOTE = "https://github.com/ARSH871-bot/pizza-ordering-system.git"
PRODUCT = {"migrator": (facts.MIGRATOR, MIGRATOR), "layout": (facts.LAYOUT, LAYOUT), "licence": (facts.LICENCE_FILE, LICENSE),
           "readme": (facts.README, README)}


def git(root, *args):
    return subprocess.run([GIT, "-C", str(root), "-c", "user.name=t", "-c", "user.email=t@example.invalid"] + list(args),
                          check=True, capture_output=True)


def write(root, rel, text):
    path = Path(root) / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")


def release_repo(root):
    """A throw-away git checkout: the four product files are committed and tagged v2.82.0, origin is the real remote."""
    for rel, text in PRODUCT.values():
        write(root, rel, text)
    git(root, "init", "-q")
    git(root, "remote", "add", "origin", REMOTE)
    git(root, "add", "-A")
    git(root, "commit", "-q", "-m", "release")
    git(root, "tag", "v2.82.0")


def retag(root, rel, text):
    """Change a product file in the release itself (commit it and move the tag), as a test of what the release holds."""
    write(root, rel, text)
    git(root, "add", "-A")
    git(root, "commit", "-q", "-m", "change %s" % rel)
    git(root, "tag", "-f", "v2.82.0")


def evidence(root, summary=None, driver=None, tests="867", checks="105", failed="0"):
    """The two git-ignored evidence files, read from disk by the facts."""
    for rel, text in ((facts.SUMMARY, SUMMARY.replace("{tests}", tests) if summary is None else summary),
                      (facts.DRIVER_LOG, DRIVER_LOG.format(checks=checks, failed=failed) if driver is None else driver)):
        if text is not None:
            write(root, rel, text)


@unittest.skipUnless(GIT, "git is not installed")
class Facts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.template = tempfile.TemporaryDirectory()
        release_repo(cls.template.name)

    @classmethod
    def tearDownClass(cls):
        cls.template.cleanup()

    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)

    def repo(self, summary=None, driver=None, tests="867", checks="105", failed="0", **product):
        """A copy of the release checkout; `product` (migrator, layout, licence, readme) changes the file in the TAG itself."""
        root = Path(self.tmp.name) / ("r%d" % len(list(Path(self.tmp.name).iterdir())))
        shutil.copytree(self.template.name, root)
        for key, text in product.items():
            retag(root, PRODUCT[key][0], text)
        evidence(root, summary, driver, tests, checks, failed)
        return root

    def refused(self, **kw):
        with self.assertRaises(facts.Refused) as why:
            facts.measure(self.repo(**kw))
        return str(why.exception)

    def test_resolve_fills_placeholders(self):
        self.assertEqual(textcheck.resolve("{tests} checks under {licence}", FACTS), "867 checks under MIT")

    def test_unknown_or_unmeasured_fact_is_refused(self):
        with self.assertRaises(facts.Refused):
            textcheck.resolve("{nothing} here", FACTS)
        with self.assertRaises(facts.Refused):
            textcheck.resolve("{tests} here", dict(FACTS, tests=""))

    def test_the_nine_facts_are_measured_from_the_sources(self):
        got = facts.measure(self.repo())
        self.assertEqual(list(got), ["version", "tests", "coverage", "gate", "checks", "upgrades", "minsize", "licence", "releases_url"])
        self.assertEqual(got, FACTS)

    def test_facts_refuse_demo_build_count(self):
        why = self.refused(tests="875")
        self.assertIn("875", why)
        self.assertIn("867", why)

    def test_facts_refuse_a_summary_whose_two_test_runs_disagree(self):
        head, _, tail = SUMMARY.replace("{tests}", "867").rpartition("867/867")  # the last count, in the Release row
        text = head + "866/866" + tail
        self.assertIn("agree", self.refused(summary=text))

    def test_facts_refuse_a_test_that_failed(self):
        text = SUMMARY.replace("{tests}", "867").replace("867/867 passed, 0 failed", "866/867 passed, 1 failed", 1)
        self.assertIn("tests-debug", self.refused(summary=text))

    def test_facts_refuse_a_step_that_is_not_pass(self):
        text = SUMMARY.replace("{tests}", "867").replace("package-smoke    PASS", "package-smoke    FAIL")
        self.assertIn("package-smoke", self.refused(summary=text))

    def test_facts_refuse_a_missing_step(self):
        text = "\n".join(l for l in SUMMARY.replace("{tests}", "867").splitlines() if not l.startswith("screenshots"))
        self.assertIn("screenshots", self.refused(summary=text))

    def test_facts_refuse_a_missing_summary(self):
        root = self.repo()
        (root / facts.SUMMARY).unlink()
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("summary", str(why.exception))

    def test_facts_refuse_another_release(self):
        text = SUMMARY.replace("{tests}", "867").replace("2.82.0-portable", "2.83.0-portable")
        self.assertIn("2.82.0", self.refused(summary=text))

    def test_facts_refuse_a_coverage_below_the_gate(self):
        text = SUMMARY.replace("{tests}", "867").replace("coverage 96.6%", "coverage 70.1%")
        self.assertIn("gate", self.refused(summary=text))

    def test_the_demo_checks_are_the_last_assertion_line(self):
        self.assertEqual(facts.measure(self.repo(checks="106"))["checks"], "106")

    def test_facts_refuse_demo_checks_that_failed(self):
        self.assertIn("FAIL", self.refused(failed="2"))
        self.assertIn("assertions", self.refused(driver="nothing useful\n"))

    def test_facts_refuse_a_demo_run_that_did_not_exit_cleanly(self):
        text = DRIVER_LOG.format(checks="105", failed="0").replace("exit code 0", "exit code 3")
        self.assertIn("exit", self.refused(driver=text))

    def test_the_upgrade_count_is_the_numbered_migrations(self):
        self.assertEqual(facts.measure(self.repo())["upgrades"], "7")
        eight = MIGRATOR.replace("    };", '        new Migration("0008_More", conn => { }),\n    };')
        self.assertEqual(facts.measure(self.repo(migrator=eight))["upgrades"], "8")

    def test_facts_refuse_migrations_that_skip_a_number(self):
        gap = MIGRATOR.replace('"0004_AddPaymentReference"', '"0009_AddPaymentReference"')
        self.assertIn("0004", self.refused(migrator=gap))
        self.assertIn("migration", self.refused(migrator="nothing here\n"))

    def test_the_minimum_window_is_the_layout_statement_not_a_button(self):
        self.assertEqual(facts.measure(self.repo())["minsize"], "1000x640")
        self.assertIn("MinimumSize", self.refused(layout="btn.MinimumSize = new Size(ScaleToDpi(80), ScaleToDpi(30));\n"))

    def test_facts_refuse_a_licence_that_is_not_mit(self):
        self.assertIn("MIT", self.refused(licence="Proprietary. All rights reserved.\n"))

    def test_facts_refuse_a_missing_releases_link(self):
        self.assertIn("releases", self.refused(readme="no link here\n"))

    def test_facts_refuse_a_repo_without_the_release_tag(self):
        root = self.repo()
        git(root, "tag", "-d", "v2.82.0")
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("v2.82.0", str(why.exception))

    def test_product_facts_come_from_the_release_tag_not_the_working_tree(self):
        root = self.repo()
        # the working tree moves on after the release: an eighth migration, another window size, another licence and README
        write(root, facts.MIGRATOR, MIGRATOR.replace("    };", '        new Migration("0008_More", conn => { }),\n    };'))
        write(root, facts.LAYOUT, LAYOUT.replace("ScaleToDpi(1000), ScaleToDpi(640)", "ScaleToDpi(1280), ScaleToDpi(720)"))
        write(root, facts.LICENCE_FILE, "Proprietary. All rights reserved.\n")
        write(root, facts.README, "[Releases page](https://github.com/someone/else/releases)\n")
        self.assertIn("0008_More", (root / facts.MIGRATOR).read_text(encoding="utf-8"))  # the working tree really differs
        got = facts.measure(root)
        self.assertEqual((got["upgrades"], got["minsize"], got["licence"], got["releases_url"]),
                         ("7", "1000x640", "MIT", "https://github.com/ARSH871-bot/pizza-ordering-system/releases"))
        self.assertEqual(got, FACTS)
        git(root, "add", "-A")  # even staged, it is not the tag
        self.assertEqual(facts.measure(root), FACTS)

    def test_the_tag_moves_the_facts_when_the_release_itself_changes(self):
        eight = MIGRATOR.replace("    };", '        new Migration("0008_More", conn => { }),\n    };')
        self.assertEqual(facts.measure(self.repo(migrator=eight))["upgrades"], "8")

    def test_a_directory_that_is_not_a_git_checkout_is_refused_not_read_from_disk(self):
        root = Path(self.tmp.name) / "plain"
        for rel, text in PRODUCT.values():
            write(root, rel, text)  # every product file is on disk and correct, but there is no git history
        evidence(root)
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("git", str(why.exception))

    def test_facts_refuse_when_git_is_not_on_this_pc(self):
        root = self.repo()
        with unittest.mock.patch.object(facts.shutil, "which", return_value=None):
            with self.assertRaises(facts.Refused) as why:
                facts.measure(root)
        self.assertIn("git is not installed", str(why.exception))

    def test_facts_refuse_a_release_tag_that_lacks_a_product_file(self):
        root = self.repo()
        git(root, "rm", "-q", facts.LICENCE_FILE)
        git(root, "commit", "-q", "-m", "drop the licence")
        git(root, "tag", "-f", "v2.82.0")
        write(root, facts.LICENCE_FILE, LICENSE)  # back on disk, but not in the release
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("not in the release tag", str(why.exception))

    def test_facts_refuse_a_releases_link_of_another_repository(self):
        root = self.repo()
        git(root, "remote", "set-url", "origin", "https://github.com/someone/else.git")
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("remote", str(why.exception))

    def test_facts_refuse_a_remote_that_cannot_be_read(self):
        root = self.repo()
        git(root, "remote", "remove", "origin")
        with self.assertRaises(facts.Refused) as why:
            facts.measure(root)
        self.assertIn("remote", str(why.exception))

    def test_the_facts_file_says_where_each_number_came_from(self):
        text = facts.facts_text(facts.measure_rows(self.repo()))
        self.assertIn("ALL PASS", text)
        for key in FACTS:
            self.assertIn(key, text)
        self.assertIn("summary.txt", text)
        self.assertTrue(text.isascii())

    @unittest.skipUnless((REPO / facts.SUMMARY).is_file(), "the v2.82 validation summary is not in this checkout")
    def test_the_real_release_facts(self):
        self.assertEqual(facts.measure(REPO), FACTS)


# ---------------------------------------------------------------- the script file

class Parsing(unittest.TestCase):
    def refused(self, text):
        with self.assertRaises(facts.Refused) as why:
            textcheck.parse_script(text)
        return str(why.exception)

    def test_the_sample_parses(self):
        script = textcheck.parse_script(SAMPLE)
        self.assertEqual([c.n for c in script.chapters], [0, 1, 2, 3, 4])
        first = script.chapters[0]
        self.assertEqual((first.id, first.title, first.target, first.engineers), ("c0", "Hook", 20.0, False))
        self.assertEqual(script.chapters[4].engineers, True)
        line = script.lines[0]
        self.assertEqual((line.id, line.chapter, line.cue), ("c0-1", 0, "picture:hook-busy-counter"))
        self.assertEqual(line.text, "It is Friday evening and the shop is full.")
        self.assertEqual(script.lines[4].cue, "clip:main-screen")
        self.assertEqual([l.id for l in script.chapters[2].lines], ["c2-1", "c2-2", "c2-3"])
        gst = [l for l in script.lines if l.id == "c2-1"][0]
        self.assertEqual(gst.explains, ("gst",))
        self.assertEqual(textcheck.parse_script(SAMPLE.replace("20 s", "0:20")).chapters[0].target, 20.0)

    def test_unknown_cue(self):
        self.assertIn("cue", self.refused(broken("picture:hook-slips", "photo:hook-slips")))
        self.assertIn("cue", self.refused(broken("picture:hook-slips", "picture:Hook Slips")))

    def test_duplicate_id(self):
        self.assertIn("twice", self.refused(broken("c0-2 |", "c0-1 |")))

    def test_malformed_line(self):
        self.assertIn("c0-3", self.refused(broken("What if the till did the careful parts for you? | picture:hook-question",
                                                  "What if the till did the careful parts for you?")))

    def test_line_before_any_chapter(self):
        self.assertIn("chapter", self.refused("c0-1 | Hello. | picture:title-card\n" + SAMPLE))

    def test_line_in_the_wrong_chapter(self):
        self.assertIn("chapter", self.refused(broken("c1-1 |", "c7-1 |")))

    def test_chapters_must_run_in_order(self):
        self.assertIn("chapter", self.refused(broken("## 3 | Thanks", "## 5 | Thanks")))
        self.assertIn("chapter", self.refused(SAMPLE.replace("## 0 | Hook", "## 1 | Hook", 1)))

    def test_a_chapter_without_lines(self):
        self.assertIn("no lines", self.refused("## 0 | Hook | 10 s\n## 1 | Next | 10 s\nc1-1 | Hi. | picture:title-card\n"))
        self.assertIn("no lines", self.refused("## 0 | Hook | 10 s\n"))

    def test_a_bad_target_or_flag(self):
        self.assertIn("target", self.refused(broken("## 0 | Hook | 20 s", "## 0 | Hook | soon")))
        self.assertIn("target", self.refused(broken("## 0 | Hook | 20 s", "## 0 | Hook | 0 s")))
        self.assertIn("header", self.refused(broken("## 0 | Hook | 20 s", "## 0 | Hook")))
        self.assertIn("engineers", self.refused(broken("| 40 s | engineers", "| 40 s | experts")))

    def test_a_comment_that_explains_an_unknown_word(self):
        self.assertIn("explains", self.refused(broken("<!-- explains: GST -->", "<!-- explains: widgets -->")))
        self.assertIn("comment", self.refused("<!-- explains: GST -->\n" + SAMPLE))

    def test_a_mistyped_line_id_is_never_silently_dropped(self):
        text = broken("c0-2 | Paper slips pile up", "c0-2| Paper slips pile up")
        text = broken("c0-3 | What if the till", "C0-3 | What if the till", text)
        script = textcheck.parse_script(text)  # it parses, but remembers the rows it could not use
        self.assertEqual([n for n, _ in script.stray], [5, 6])
        found = problems(text)
        self.assertTrue(has(found, "c0-2| Paper slips"), found)
        self.assertTrue(has(found, "C0-3 | What if"), found)
        self.assertEqual(sum("would be dropped" in p for p in found), 2, found)
        self.assertEqual([l.id for l in script.chapters[0].lines], ["c0-1", "c0-4"])

    def test_any_row_after_the_first_chapter_that_is_not_a_line_is_reported(self):
        for stray in ("Remember to add a joke here.", "- a bullet", "| a | table |", "c0-9: wrong separator | picture:x"):
            found = problems(broken("c1-1 |", stray + "\nc1-1 |"))
            self.assertTrue(has(found, "would be dropped"), (stray, found))

    def test_notes_before_the_first_chapter_and_comments_are_allowed(self):
        text = "# Title\n\nA short note for the reader before the chapters begin.\n" + SAMPLE
        self.assertEqual(problems(text), [])
        self.assertTrue(has(problems("C0-1 | Hi. | picture:x\n" + SAMPLE), "would be dropped"))
        hidden = broken("c1-1 |", "<!--\nc1-9 | a line inside a comment is not script | picture:x\n-->\n<!-- a note -->\nc1-1 |")
        self.assertEqual(problems(hidden), [])
        self.assertNotIn("c1-9", [l.id for l in textcheck.parse_script(hidden).lines])

    def test_a_comment_that_is_never_closed_would_swallow_the_script(self):
        self.assertIn("never closed", self.refused(broken("c1-1 |", "<!-- oops\nc1-1 |")))  # swallows chapter 2's header
        self.assertIn("never closed", self.refused("## 0 | Hook | 20 s\nc0-1 | Hello. | picture:hook-x\n<!-- oops\nc0-2 | I vanish. | picture:x\n"))

    def test_a_double_space_after_the_pipe_still_parses(self):
        script = textcheck.parse_script(broken("c0-4 | Hi,", "c0-4 |  Hi,"))
        self.assertIn("c0-4", [l.id for l in script.lines])
        self.assertEqual(script.stray, ())

    def test_notes_are_kept(self):
        text = broken("c0-2 | Paper slips pile up beside the cash register, and one total is wrong. | picture:hook-slips\n",
                      "c0-2 | Paper slips pile up beside the cash register, and one total is wrong. | picture:hook-slips\n"
                      "<!-- stands for: the paper slips a till replaces -->\n")
        line = [l for l in textcheck.parse_script(text).lines if l.id == "c0-2"][0]
        self.assertEqual(line.note, "the paper slips a till replaces")


# ---------------------------------------------------------------- the checks

class Checks(unittest.TestCase):
    def caught(self, old, new, word, text=SAMPLE):
        found = problems(broken(old, new, text))
        self.assertTrue(has(found, word), "%r not caught: %s" % (word, found))

    def test_the_sample_passes(self):
        self.assertEqual(problems(), [])

    # plain words (design section 8)
    def test_a_plain_word_with_no_explanation_fails(self):
        for word in ("database", "SQLite", "Dapper", "migration", "idempotent", "hashed", "PBKDF2", "encryption", "unit test",
                     "coverage", "CI", "pull request", "repository", "service", "WinForms", ".NET", "UI Automation", "API"):
            self.caught("and it needs no internet.", "and it needs no %s." % word, "plain word")

    def test_plain_word_before_explanation_fails(self):
        text = broken("c2-1 | The government in New Zealand adds a 15% sales tax, and the shop calls it GST. | clip:checkout\n"
                      "<!-- explains: GST -->\n"
                      "c2-2 | With PIZZA10 the total is $46.21. The customer pays $50 and gets $3.79 back. | clip:review-totals\n",
                      "c2-1 | With PIZZA10 the total is $46.21, and GST is added. | clip:review-totals\n"
                      "c2-2 | The government in New Zealand adds a 15% sales tax, and the shop calls it GST. | clip:checkout\n"
                      "<!-- explains: GST -->\n")
        found = problems(text)
        self.assertTrue(has(found, "before it is explained"), found)
        self.assertTrue(has(found, "c2-1"), found)

    def test_a_term_explained_in_its_own_line_is_fine(self):
        self.assertEqual(problems(), [])  # c2-1 uses GST and carries the explanation itself

    def test_the_explanation_must_be_in_everyday_words(self):
        self.caught("a 15% sales tax, and the shop calls it GST.", "a tax, and the shop calls it GST.", "sales tax")

    def test_an_explanation_in_another_chapter_does_not_count(self):
        text = broken("c3-1 | Thanks for watching. I'm Arsh. |", "c3-1 | Thanks for watching, and GST is easy. I'm Arsh. |")
        self.assertTrue(has(problems(text), "never explained"), problems(text))

    def test_technical_words_are_allowed_in_the_engineers_chapter(self):
        self.assertEqual([p for p in problems() if "plain word" in p], [])
        text = broken("The orders live in SQLite", "The orders live in a database in SQLite")
        self.assertEqual([p for p in problems(text) if "plain word" in p], [])

    # honesty and anti-goals (design sections 4 and 12)
    def test_the_forbidden_claims(self):
        for old_new in (("It is free", "It is secure and free"), ("It is free", "It is unhackable and free"),
                        ("It is free", "It is 100% free"), ("It is free", "It was certified and free"),
                        ("It is free", "It never fails and is free"), ("It is free", "It is ready for production and free"),
                        ("It is free", "It is guaranteed and free"), ("It is free", "It is used by 200 shops and free"),
                        ("It is free", "Real shops use it and it is free")):
            self.caught(old_new[0], old_new[1], "anti-goal")

    def test_a_denied_claim_is_allowed(self):
        text = broken("It is free", "It is not certified, and there is no guarantee, and it is free")
        self.assertEqual([p for p in problems(text) if "anti-goal" in p], [])

    def test_the_demo_build_count_is_never_said(self):
        self.caught("It is free", "It has 875 checks and is free", "875")

    def test_hiring_framing(self):
        self.caught("It is free", "I made this to show employers, and it is free", "hiring")
        self.caught("It is free", "This is my portfolio piece and it is free", "hiring")

    def test_tools_that_wrote_the_code_are_not_named(self):
        self.caught("It is free", "Claude wrote it and it is free", "tool")
        self.caught("It is free", "An AI wrote it and it is free", "tool")

    def test_one_word_for_one_thing(self):
        self.caught("It is free", "The basket is free", "one word")
        self.caught("It is free", "The VAT is free", "one word")

    # readability (design section 8)
    def test_a_sentence_over_twenty_words(self):
        long = " ".join(["word"] * 21) + "."
        self.caught("It is Friday evening and the shop is full.", long, "sentence")

    def test_average_sentence_length(self):
        found = textcheck.reading_problems([textcheck.Line("c1-1", 1, " ".join(["plain"] * 16) + ".", "picture:x")] * 3, {})
        self.assertTrue(has(found, "average"), found)

    def test_grade_over_7_fails(self):
        hard = "Unquestionably, comprehensive documentation necessitates considerable organisational infrastructure."
        found = textcheck.reading_problems([textcheck.Line("c1-1", 1, hard, "picture:x")], {})
        self.assertTrue(has(found, "grade"), found)
        mini = "## 0 | Hook | 60 s\nc0-1 | %s | picture:hook-x\n" % hard
        self.assertTrue(has(problems(mini), "grade"), problems(mini))

    def test_the_engineers_chapter_is_not_held_to_grade_7(self):
        hard = "Unquestionably, comprehensive documentation necessitates considerable organisational infrastructure."
        found = problems(broken("The orders live in SQLite, and the automatic checks run on every single pull request.", hard))
        self.assertFalse(has(found, "grade"), found)

    def test_a_line_must_end_with_a_stop(self):
        self.caught("Thanks for watching. I'm Arsh.", "Thanks for watching. I'm Arsh", "full stop")

    def test_more_than_155_words_a_minute_is_caught(self):
        # one-syllable words are spoken at about 200 words a minute of speech; the planned 600 s does not matter, gaps are not counted
        fast = "Run, go, jump, sit, stand, come, look, walk, wait, hop. " * 3 + "I'm Arsh."
        text = broken("## 3 | Thanks | 10 s\nc3-1 | Thanks for watching. I'm Arsh. |", "## 3 | Thanks | 600 s\nc3-1 | %s |" % fast)
        found = problems(text)
        self.assertTrue(has(found, "chapter 3: about 18"), found)  # 46 words, 15 s of estimated speech
        self.assertTrue(has(found, "at most 155"), found)
        self.assertTrue(has(found, "of speech"), found)

    def test_an_estimated_effective_rate_over_140_with_the_pauses_is_caught(self):
        # long two-sentence lines at an estimated 153 words a minute of speech (inside the 155 gate) run at about 148 with the pauses
        one = "Then the staff members greet each customer, take the order, and send it to the kitchen right away."
        body = "".join("c0-%d | %s %s | picture:%s\n" % (i, one, one, "hook-busy-counter" if i == 1 else "title-card") for i in range(1, 5))
        text = "## 0 | Hook | 60 s\n" + body.replace("right away. Then", "right away. Then") + "c0-5 | I'm Arsh. | picture:title-card\n"
        found = problems(text)
        self.assertTrue(has(found, "including the pauses between lines"), found)
        self.assertFalse(has(found, "words a minute of speech by estimate"), found)

    def test_the_estimate_uses_the_speech_only_definition(self):
        words = 12
        seconds = textcheck.estimate_speech_seconds("Run, go, jump, sit, stand, come, look, walk, wait, hop. I'm Arsh.")
        self.assertAlmostEqual(seconds, 12 / textcheck.SYLLABLES_PER_SECOND, places=6)  # syllables, not chapter length or gaps
        self.assertAlmostEqual(textcheck.words_a_minute(words, seconds), 60 * textcheck.SYLLABLES_PER_SECOND, places=6)
        self.assertGreater(textcheck.words_a_minute(words, seconds), textcheck.WPM_MAX)

    def test_the_whole_video_is_at_most_thirty_minutes(self):
        found = problems(broken("## 4 | For the curious engineers | 40 s", "## 4 | For the curious engineers | 1800 s"))
        self.assertTrue(has(found, "30:00"), found)

    # facts and placeholders
    def test_an_unknown_placeholder(self):
        self.caught("under the {licence} licence", "under the {licenze} licence", "unknown placeholder")

    def test_a_fact_that_cannot_be_measured_is_refused(self):
        found = problems(SAMPLE, dict(FACTS, tests=None))
        self.assertTrue(has(found, "tests"), found)

    def test_a_measured_number_written_by_hand_is_caught(self):
        self.caught("Every one of the {tests} checks", "Every one of the 867 checks", "{tests}")
        self.caught("under the {licence} licence", "under version 2.82.0", "{version}")
        self.assertEqual(problems(broken("{tests} checks", "{tests} checks, kept for the last 7 days")), [])

    def test_the_web_address_is_not_narrated(self):
        self.caught("under the {licence} licence", "at {releases_url} for everyone", "web address")

    # spelling
    def test_a_misspelling(self):
        self.caught("It is free", "It is fre", "spelling")

    PAIRS = (  # (American, New Zealand): one family or pair each
        ("customize", "customise"), ("customized", "customised"), ("customizing", "customising"), ("organizing", "organising"),
        ("organization", "organisation"), ("organizer", "organiser"), ("authorize", "authorise"), ("minimize", "minimise"),
        ("recognized", "recognised"), ("summarize", "summarise"), ("apologize", "apologise"), ("itemize", "itemise"),
        ("analyze", "analyse"), ("neighbor", "neighbour"), ("honor", "honour"), ("flavor", "flavour"), ("labor", "labour"),
        ("color", "colour"), ("colored", "coloured"), ("colorful", "colourful"), ("favorite", "favourite"), ("behavior", "behaviour"),
        ("meter", "metre"), ("theater", "theatre"), ("center", "centre"), ("centered", "centred"), ("traveling", "travelling"),
        ("labeled", "labelled"), ("canceled", "cancelled"), ("modeling", "modelling"), ("jeweler", "jeweller"),
        ("defense", "defence"), ("license", "licence"), ("catalog", "catalogue"), ("dialog", "dialogue"), ("gray", "grey"),
        ("fulfill", "fulfil"), ("mold", "mould"), ("aging", "ageing"))

    def test_american_spellings_are_flagged_by_pattern_and_new_zealand_ones_pass(self):
        for american, nz in self.PAIRS:
            flagged = textcheck.spelling_problems(["The shop will %s it." % american])
            self.assertTrue(any("American" in f and nz in f for f in flagged), (american, flagged))
            self.assertEqual(textcheck.spelling_problems(["The shop will %s it." % nz]), [], nz)

    def test_the_review_words_are_flagged_through_the_whole_check(self):
        for american, nz in (("customize", "customise"), ("organizing", "organising"), ("authorize", "authorise"),
                             ("neighbor", "neighbour"), ("honor", "honour"), ("meter", "metre"), ("theater", "theatre")):
            self.caught("It is free", "It is free to %s" % american, "American")
            self.assertEqual([p for p in problems(broken("It is free", "It is free to %s" % nz)) if "spelling" in p], [], nz)

    def test_words_that_are_the_same_in_both_styles_pass(self):
        ok = "size sizes sized sizing resize resized oversized prize prizes seize seized capsize program programs rise surprise " \
             "advertise exercise promise wise noise quiz humorous vigorous honorary laboratory century centred"
        self.assertEqual(textcheck.spelling_problems([ok]), [])

    def test_a_typo_in_a_new_zealand_looking_word_is_still_caught(self):
        for typo in ("favourit", "organisatoin", "customisee", "neighbourr", "colourfull"):
            self.assertTrue(textcheck.spelling_problems(["The %s shop." % typo]), typo)

    def test_american_spelling_is_caught_in_the_engineers_chapter_too(self):
        self.assertTrue(has(problems(broken("The orders live in SQLite", "The orders live in SQLite, a catalog")), "American"))

    def test_the_names_on_the_list_pass(self):
        text = broken("It is free", "Arsh and Mia and Sam say hello, and it is free")
        self.assertEqual([p for p in problems(text) if "spelling" in p], [])

    # reading the codes aloud
    def test_an_all_caps_word_needs_a_pronunciation(self):
        self.caught("It is free", "It is a POS and free", "pronunciation")
        self.assertEqual([p for p in problems() if "pronunciation" in p], [])

    def test_a_symbol_left_unspoken(self):
        self.caught("It is free", "It is free (see https://example.com)", "spoken")

    # the person and the hook
    def test_arsh_in_the_first_and_last_chapters(self):
        self.caught("Hi, I'm Arsh. This is Pizza Express", "Hi, I'm here. This is Pizza Express", "Arsh")
        self.caught("Thanks for watching. I'm Arsh.", "Thanks for watching.", "Arsh")

    def test_the_hook_shows_a_problem_before_the_app_is_named(self):
        no_cue = problems(SAMPLE.replace("picture:hook-", "picture:plain-"))
        self.assertTrue(has(no_cue, "hook"), no_cue)
        early = problems(broken("It is Friday evening and the shop is full.", "Pizza Express is a till app."))
        self.assertTrue(has(early, "hook"), early)

    def test_the_hook_problem_must_come_within_15_seconds(self):
        filler = "c0-0 | " + " ".join(["The shop is busy and the shop is full"] * 6) + ". | picture:title-card\n"
        late = broken("c0-1 |", filler.replace("c0-0", "c0-9") + "c0-1 |")
        self.assertTrue(has(problems(late), "15 seconds"), problems(late))

    def test_a_whole_video_needs_chapters_0_to_16(self):
        script = textcheck.parse_script(SAMPLE)
        found = textcheck.full_script_problems(script)
        self.assertTrue(has(found, "chapter 5"), found)
        full = "\n".join("## %d | Chapter %d | 60 s\nc%d-1 | Hello there. | picture:x\n" % (n, n, n) for n in range(17))
        self.assertEqual([p for p in textcheck.full_script_problems(textcheck.parse_script(full)) if "chapter" in p and "missing" in p], [])

    def test_the_restaurant_chain_is_disowned_in_chapter_1(self):
        script = textcheck.parse_script(broken("It is not connected to the PizzaExpress restaurants.", "It is simple."))
        self.assertTrue(has(textcheck.full_script_problems(script), "restaurants"), textcheck.full_script_problems(script))


# ---------------------------------------------------------------- the voice

def write_tone(path, seconds, rate=24000, level=8000):
    n = int(seconds * rate)
    samples = array("h", [level if (i // 20) % 2 else -level for i in range(n)])
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(samples.tobytes())


def fake_runner(calls, seconds_per_word=0.4, seconds_for=None):
    """Stands for voice.py in the voice environment: one tone per job, as long as its words and slower speeds make it
    (`seconds_for(text)` gives a line's length at speed 1.0 when a test needs a particular one)."""
    def run(job_file):
        jobs = json.loads(Path(job_file).read_text(encoding="ascii"))
        calls.append(jobs)
        for j in jobs:
            base = seconds_for(j["text"]) if seconds_for else len(j["text"].split()) * seconds_per_word
            write_tone(j["out"], base / j["speed"])
        return "fake voice ran %d jobs\n" % len(jobs)
    return run


class Voice(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.out = Path(self.tmp.name) / "voice"

    def test_cache_key_follows_text_voice_and_speed(self):
        a = voice.voice_key("Hello.", "am_michael", 0.85)
        self.assertEqual(a, voice.voice_key("Hello.", "am_michael", 0.85))
        self.assertNotEqual(a, voice.voice_key("Hello!", "am_michael", 0.85))
        self.assertNotEqual(a, voice.voice_key("Hello.", "af_heart", 0.85))
        self.assertNotEqual(a, voice.voice_key("Hello.", "am_michael", 0.9))
        self.assertEqual(len(a), 64)

    def test_the_default_voice_is_michael(self):
        self.assertEqual(voice.VOICE, "am_michael")

    def test_wav_length_is_read_from_the_header(self):
        path = Path(self.tmp.name) / "x.wav"
        write_tone(path, 0.5)
        self.assertAlmostEqual(yt.wav_seconds(path), 0.5, places=3)

    def test_speak_returns_a_wav_for_every_id_and_speaks_each_text_once(self):
        calls = []
        paths = voice.speak([("a", "One two."), ("b", "Three four five."), ("c", "One two.")], self.out, runner=fake_runner(calls))
        self.assertEqual(sorted(paths), ["a", "b", "c"])
        self.assertEqual(paths["a"], paths["c"])  # the same words share one file
        self.assertEqual(len(calls), 1)
        self.assertEqual(len(calls[0]), 2)
        self.assertTrue(all(p.is_file() and p.suffix == ".wav" and self.out in p.parents for p in paths.values()))
        self.assertTrue(all(j["voice"] == "am_michael" and j["speed"] == 1.0 for j in calls[0]))

    def test_a_line_already_in_the_cache_is_not_spoken_again(self):
        calls = []
        run = fake_runner(calls)
        voice.speak([("a", "One two.")], self.out, runner=run)
        voice.speak([("a", "One two."), ("b", "New words.")], self.out, runner=run)
        self.assertEqual([len(c) for c in calls], [1, 1])
        voice.speak([("a", "One two."), ("b", "New words.")], self.out, runner=run)
        self.assertEqual(len(calls), 2)  # nothing left to speak: the voice did not run at all

    def test_another_voice_or_speed_is_another_file(self):
        calls = []
        run = fake_runner(calls)
        a = voice.speak([("a", "One two.")], self.out, runner=run)["a"]
        b = voice.speak([("a", "One two.")], self.out, speed=0.9, runner=run)["a"]
        c = voice.speak([("a", "One two.")], self.out, voice="af_heart", runner=run)["a"]
        self.assertEqual(len({a, b, c}), 3)

    def test_a_runner_that_writes_nothing_is_refused(self):
        with self.assertRaises(facts.Refused):
            voice.speak([("a", "One two.")], self.out, runner=lambda job: "")

    def test_the_log_of_the_voice_run_is_kept(self):
        voice.speak([("a", "One two.")], self.out, runner=fake_runner([]))
        self.assertIn("fake voice ran 1 jobs", (self.out / "voice.log").read_text(encoding="ascii"))

    @unittest.skipUnless(voice.MODEL_SUMS.is_file(), "the voice model is not on this PC")
    def test_the_model_sums_file_names_the_model(self):
        self.assertEqual(len(voice.model_sha()), 64)

    def test_the_runner_checks_the_model_and_shuts_the_network(self):
        source = (HERE / "voice.py").read_text(encoding="ascii")
        self.assertLess(source.index("shut_network()", source.index("def batch")), source.index("from kokoro_onnx import Kokoro"))
        self.assertLess(source.index("check_model()", source.index("def batch")), source.index("from kokoro_onnx import Kokoro"))
        self.assertIn("network off", source)
        self.assertIn("model hash check", source)

    def test_the_network_refusal_is_real(self):
        import socket
        before = (socket.socket.connect, socket.create_connection, socket.getaddrinfo)
        try:
            voice.shut_network()
            with self.assertRaises(OSError):
                socket.create_connection(("example.com", 80), timeout=1)
        finally:
            socket.socket.connect, socket.create_connection, socket.getaddrinfo = before

    def test_the_model_check_names_a_file_that_does_not_match(self):
        sums = Path(self.tmp.name) / "SHA256SUMS.txt"
        model, voices = Path(self.tmp.name) / "kokoro-v1.0.onnx", Path(self.tmp.name) / "voices-v1.0.bin"
        model.write_bytes(b"model")
        voices.write_bytes(b"voices")
        sums.write_text("# a comment\n%s  kokoro-v1.0.onnx\n%s  voices-v1.0.bin\n" % (voice.file_sha256(model), voice.file_sha256(voices)),
                        encoding="ascii")
        self.assertEqual(voice.check_model(sums, (model, voices)), ["kokoro-v1.0.onnx", "voices-v1.0.bin"])
        voices.write_bytes(b"swapped")
        with self.assertRaises(SystemExit) as why:
            voice.check_model(sums, (model, voices))
        self.assertIn("voices-v1.0.bin", str(why.exception))


class Edges(unittest.TestCase):
    """The voice leaves quiet before and after each line; the build keeps only a short pad, so gaps are the gaps it sets."""

    def make(self, folder):
        path = Path(folder) / "line.wav"
        rate = 24000
        body = b"".join((8000 if (i // 20) % 2 else -8000).to_bytes(2, "little", signed=True) for i in range(int(0.5 * rate)))
        with wave.open(str(path), "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(rate)
            w.writeframes(b"\x00\x00" * int(0.3 * rate) + body + b"\x00\x00" * int(0.4 * rate))
        return path

    def test_quiet_edges_are_cut_to_a_short_pad(self):
        with tempfile.TemporaryDirectory() as d:
            path = self.make(d)
            self.assertAlmostEqual(yt.wav_seconds(path), 1.2, places=3)
            self.assertAlmostEqual(yt.speech_seconds(path), 0.5 + yt.LEAD_PAD + yt.EDGE_PAD, places=2)

    def test_the_cut_edges_fade_so_nothing_clicks(self):
        with tempfile.TemporaryDirectory() as d:
            rate, frames = yt.trimmed(self.make(d))
            samples = array("h")
            samples.frombytes(frames)
            self.assertEqual(rate, 24000)
            self.assertEqual(samples[0], 0)
            self.assertEqual(samples[-1], 0)
            self.assertLess(abs(samples[int(0.002 * rate)]), 8000)  # still fading in two milliseconds later


def L(ident, chapter, cue="picture:x", text="Words."):
    return textcheck.Line(ident, chapter, text, cue)


class Timeline(unittest.TestCase):
    LINES = [L("a", 0), L("b", 0), L("c", 1)]

    def test_lines_follow_each_other_with_gaps(self):
        entries = yt.timeline(self.LINES, {"a": 2.0, "b": 3.0, "c": 1.0})
        lead = yt.LEAD
        starts = [lead, lead + 2.0 + yt.GAP, lead + 5.0 + yt.GAP + yt.CHAPTER_GAP]  # a new chapter waits a little longer
        for got, want in zip([e["start"] for e in entries], starts):
            self.assertAlmostEqual(got, want, places=3)
        self.assertGreater(yt.CHAPTER_GAP, yt.GAP)
        self.assertEqual([e["id"] for e in entries], ["a", "b", "c"])

    def test_no_silence_over_two_seconds(self):
        entries = yt.timeline(self.LINES, {"a": 2.0, "b": 3.0, "c": 1.0})
        self.assertEqual(yt.silence_problems(entries), [])
        entries[1]["start"] += 2.2
        self.assertTrue(yt.silence_problems(entries))
        self.assertEqual(yt.MAX_SILENCE, 2.0)

    def test_a_clip_line_stays_up_long_enough_to_read(self):
        lines = [L("a", 0, cue="clip:checkout"), L("b", 0)]
        entries = yt.timeline(lines, {"a": 2.4, "b": 1.0})
        self.assertGreaterEqual(entries[1]["start"] - entries[0]["start"], yt.CLIP_MIN)

    def test_length_rules(self):
        self.assertEqual(yt.length_problems(total=1200.0), [])
        self.assertTrue(has(yt.length_problems(total=1801.0), "30:00"))
        self.assertEqual(yt.length_problems(total=1800.0), [])


class Pace(unittest.TestCase):
    """Ruling R-Y5: SPEED 0.9 adaptive with a floor of 0.82; speech-only words a minute per chapter and overall at most 155 (fails);
    the effective rate including the pauses between lines at most 140 (fails); one line above 170 only warns."""

    def test_the_pace_constants_are_the_natural_ones(self):
        self.assertEqual((yt.SPEED, yt.SPEED_FLOOR), (0.9, 0.82))  # R-Y4: natural voice, not 0.75
        self.assertEqual((yt.WPM_MAX, yt.EFFECTIVE_WPM_MAX, yt.LINE_WARN_WPM), (155, 140, 170))
        self.assertAlmostEqual(yt.RUSH_WPS * 60, yt.WPM_MAX)  # the per-line slowing follows the 155 gate

    def test_a_rushed_line_is_slowed_only_as_much_as_it_needs(self):
        import math
        self.assertEqual(yt.adapted_speed(words=10, seconds=3.7, base=0.9), math.floor(0.9 * yt.RUSH_WPS / (10 / 3.7) * 100) / 100)
        self.assertLess(yt.adapted_speed(words=10, seconds=3.7, base=0.9), 0.9)
        self.assertGreater(yt.adapted_speed(words=10, seconds=3.7, base=0.9), yt.SPEED_FLOOR)

    def test_a_line_at_an_ordinary_pace_is_left_alone(self):
        self.assertEqual(yt.adapted_speed(words=10, seconds=4.5, base=0.9), 0.9)  # 133 words a minute
        self.assertEqual(yt.adapted_speed(words=155, seconds=60.0, base=0.9), 0.9)  # exactly 155: not rushed

    def test_the_slowing_stops_at_the_floor(self):
        self.assertEqual(yt.adapted_speed(words=10, seconds=0.5, base=0.9), yt.SPEED_FLOOR)
        self.assertEqual(yt.adapted_speed(words=10, seconds=1.0, base=yt.SPEED_FLOOR), yt.SPEED_FLOOR)

    def test_lines_are_spoken_at_the_least_slowing_that_meets_155_and_never_below_the_floor(self):
        with tempfile.TemporaryDirectory() as d:
            calls = []
            lines = [("fast", "one two three four five six seven eight"), ("calm", "one two three"), ("toofast", "a b c d e f g h")]
            length = {"one two three four five six seven eight": 2.7, "one two three": 2.6, "a b c d e f g h": 2.0}  # seconds at speed 1.0
            paths, speeds = yt.pace_lines(lines, Path(d), speed=0.9, runner=fake_runner(calls, seconds_for=lambda text: length[text]))
            self.assertEqual(speeds["calm"], 0.9)  # 61 words a minute: left alone
            self.assertTrue(yt.SPEED_FLOOR < speeds["fast"] < 0.9, speeds)  # 156 words a minute at 0.9: slowed a little, not to the floor
            self.assertEqual(speeds["toofast"], yt.SPEED_FLOOR)  # 191 at the floor: slowed as far as allowed, no further
            self.assertEqual(yt.speak_paced(lines, Path(d), speed=0.9, runner=fake_runner([], seconds_for=lambda t: length[t])), paths)
            wpm = {i: textcheck.words_a_minute(len(text.split()), yt.speech_seconds(paths[i])) for i, text in lines}
            self.assertLessEqual(wpm["fast"], 155.0)
            self.assertGreater(wpm["fast"], 145.0)  # just under the limit, not slowed more than needed
            self.assertGreater(wpm["toofast"], 155.0)
            self.assertTrue(all(j["speed"] >= yt.SPEED_FLOOR for batch in calls for j in batch), "a line was spoken below the floor")

    def test_a_chapter_at_160_fails_and_one_at_155_or_150_passes(self):
        def chapter(words_per_line, seconds_each, n=5):
            lines = [L("c0-%d" % i, 0) for i in range(1, n + 1)]
            said = {l.id: " ".join(["w"] * words_per_line) for l in lines}
            return lines, said, {l.id: seconds_each for l in lines}
        lines, said, seconds = chapter(8, 3.0)  # 160 words a minute of speech
        found = yt.pace_problems(lines, said, seconds)
        self.assertTrue(has(found, "chapter 0"), found)
        self.assertTrue(has(found, "at most 155"), found)
        self.assertTrue(has(found, "whole narration"), found)
        for words, secs in ((155, 60.0), (5, 2.0), (15, 6.0)):  # 155, 150 and 150 words a minute
            self.assertEqual(yt.pace_problems(*chapter(words, secs, n=1)), [], (words, secs))

    def test_a_single_175_line_in_a_150_chapter_only_warns(self):
        lines = [L("c0-%d" % i, 0) for i in range(1, 6)]
        said = {l.id: "one two three four five six seven" for l in lines}
        seconds = {"c0-1": 2.4, "c0-2": 2.9, "c0-3": 2.9, "c0-4": 2.9, "c0-5": 2.9}  # 175 on the first line; the chapter is 150
        speeds = {l.id: yt.SPEED_FLOOR if l.id == "c0-1" else 0.9 for l in lines}
        self.assertAlmostEqual(yt.speech_pace(lines, said, seconds)[0][2], 150.0, places=1)
        self.assertEqual(yt.pace_problems(lines, said, seconds), [])  # no build-failing problem
        warned = yt.line_pace_warnings(lines, said, seconds, speeds)
        self.assertEqual(len(warned), 1, warned)
        self.assertIn("c0-1", warned[0])
        self.assertIn("175", warned[0])
        self.assertIn("0.82", warned[0])
        # between 155 and 170 is fine, exactly 170 too; only above 170 is listed
        self.assertEqual(yt.line_pace_warnings([L("a", 0)], {"a": "w " * 7}, {"a": 2.5}, {"a": 0.82}), [])  # 168
        self.assertEqual(yt.line_pace_warnings([L("a", 0)], {"a": " ".join(["w"] * 17)}, {"a": 6.0}, {"a": 0.82}), [])  # exactly 170

    def test_an_overall_effective_rate_of_145_with_the_pauses_fails(self):
        lines = [L("c0-%d" % i, 0) for i in range(1, 5)]
        said = {l.id: " ".join(["w"] * 27) for l in lines}  # long lines: the 0.5 s pauses cost little
        seconds = {l.id: 10.8 for l in lines}  # 150 words a minute of speech: passes the speech gate
        self.assertEqual(yt.pace_problems(lines, said, seconds), [])
        entries = yt.timeline(lines, seconds)
        self.assertAlmostEqual(textcheck.effective_wpm(entries, 108), 145.0, delta=0.5)
        found = yt.effective_problems(entries, said)
        self.assertEqual(len(found), 1, found)
        self.assertIn("pauses between lines", found[0])
        self.assertIn("at most 140", found[0])
        slower = {l.id: 11.6 for l in lines}  # 140 of speech, about 135 with the pauses
        self.assertEqual(yt.effective_problems(yt.timeline(lines, slower), said), [])

    def test_the_pauses_and_the_footage_holds_count_in_the_effective_rate_only(self):
        lines = [L("c0-%d" % i, 0, cue="clip:checkout") for i in range(1, 4)]  # a clip is held on screen for 3.2 s at least
        said = {l.id: "one two three four five six seven" for l in lines}
        seconds = {l.id: 2.4 for l in lines}  # 175 words a minute of speech
        entries = yt.timeline(lines, seconds)
        self.assertGreater(entries[2]["start"] - entries[0]["start"], 2 * 2.4)
        self.assertLess(textcheck.effective_wpm(entries, 21), 175 - 30)  # the holds lower the effective rate
        self.assertTrue(has(yt.pace_problems(lines, said, seconds), "chapter 0"))  # the speech figure is unaffected by them

    def test_words_a_minute_is_measured_over_the_speech_only(self):
        lines = [L("c0-%d" % i, 0) for i in range(1, 6)]
        said = {l.id: "one two three four five six seven" for l in lines}  # 7 words a line
        seconds = {l.id: 2.4 for l in lines}  # 175 words a minute while the voice is speaking
        entries = yt.timeline(lines, seconds)
        whole = 35 / (entries[-1]["said"] / 60.0)  # words over the timeline, gaps included
        self.assertLess(whole, yt.WPM_MAX)  # a timeline figure alone would have let this chapter through the speech gate
        self.assertAlmostEqual(yt.speech_pace(lines, said, seconds)[0][2], 175.0, places=1)
        found = yt.pace_problems(lines, said, seconds)
        self.assertTrue(has(found, "chapter 0"), found)
        self.assertTrue(has(found, "whole narration"), found)

    def test_a_slow_chapter_does_not_hide_a_fast_one(self):
        fast = [L("c0-%d" % i, 0) for i in range(1, 4)]
        slow = [L("c1-%d" % i, 1) for i in range(1, 5)]
        lines = fast + slow
        said = {l.id: "one two three four five six seven" for l in lines}
        seconds = dict({l.id: 2.4 for l in fast}, **{l.id: 3.5 for l in slow})  # 175 and 120 words a minute
        found = yt.pace_problems(lines, said, seconds)
        self.assertEqual(len(found), 1, found)  # overall is 139: only chapter 0 fails
        self.assertTrue(found[0].startswith("chapter 0"), found)

    def test_a_voice_at_a_calm_pace_passes(self):
        lines = [L("c0-%d" % i, 0) for i in range(1, 4)]
        said = {l.id: "one two three four five six seven" for l in lines}
        self.assertEqual(yt.pace_problems(lines, said, {l.id: 3.0 for l in lines}), [])  # 140 words a minute
        self.assertEqual(yt.effective_problems(yt.timeline(lines, {l.id: 3.0 for l in lines}), said), [])


class Hook(unittest.TestCase):
    def test_the_problem_is_named_within_fifteen_seconds(self):
        ok = [{"id": "c0-2", "cue": "picture:hook-slips", "said": 6.0}]
        self.assertEqual(yt.hook_problems(ok), [])
        late = [{"id": "c0-2", "cue": "picture:hook-slips", "said": 16.5}]
        self.assertTrue(has(yt.hook_problems(late), "15 seconds"))
        self.assertTrue(yt.hook_problems([{"id": "c0-1", "cue": "picture:title-card", "said": 2.0}]))


class Commands(unittest.TestCase):
    def test_the_cli_names_its_commands(self):
        self.assertEqual(yt.main(["yt.py", "nonsense"]), 2)

    def test_the_run_folders_live_under_artifacts_youtube(self):
        self.assertEqual(yt.OUT_ROOT, REPO / "artifacts" / "youtube")

    def test_the_sample_sentences_pass_the_voice_rules(self):
        text = " ".join(t for _, t in yt.VOICE_SAMPLE)
        self.assertTrue(text.isascii())
        for _, line in yt.VOICE_SAMPLE:
            self.assertFalse(any(c.isdigit() for c in textcheck.spoken(line, FACTS)))


if __name__ == "__main__":
    unittest.main()
