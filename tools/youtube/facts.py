"""facts.py: the numbers of the video, measured from the sources of the released v2.82.0 and from nothing else.

    measure(repo) -> {"version", "tests", "coverage", "gate", "checks", "upgrades", "minsize", "licence", "releases_url"}

Every value is read from a file of the repository and refused (Refused) when its source is missing, does not say PASS,
or belongs to another build. The unreleased demo build had 875 tests: a summary that shows any count but the release's
867 is refused, so the video can never quote it.

Sources (design: docs/superpowers/specs/2026-12-10-youtube-video-design.md, sections 6 and 14):
  summary   TestResults/validate-v2.82/summary.txt             version, tests, coverage, gate (all 8 steps must say PASS)
  driver    artifacts/demo/20261209-0902/driver.log            the last "assertions so far: N PASS, 0 FAIL" line
  migrator  WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs   the numbered migrations (schema upgrades)
  layout    WindowsFormsApplication3/Form1.Layout.cs           the window's MinimumSize statement
  licence   LICENSE                                            MIT
  readme    README.md                                          the releases page link
The product files (migrator, layout, LICENSE, README) are always read from the git tag v2.82.0 (git show), never from the
working tree, so a later change to the product cannot move a number of this video. A directory that is not a git checkout, a PC
without git, or a repository without that tag is refused: the facts are never silently taken from whatever is on disk.
The summary and the driver log are git-ignored evidence files and are read from disk.
"""
import re
import shutil
import subprocess
from dataclasses import dataclass
from pathlib import Path


class Refused(Exception):
    """A rule the build will not break; the message says which."""


RELEASE_VERSION, RELEASE_TAG, RELEASE_TESTS = "2.82.0", "v2.82.0", 867  # what makes a source "the release"
KEYS = ("version", "tests", "coverage", "gate", "checks", "upgrades", "minsize", "licence", "releases_url")

SUMMARY = "TestResults/validate-v2.82/summary.txt"
DRIVER_LOG = "artifacts/demo/20261209-0902/driver.log"
MIGRATOR = "WindowsFormsApplication3/Infrastructure/DatabaseMigrator.cs"
LAYOUT = "WindowsFormsApplication3/Form1.Layout.cs"
LICENCE_FILE = "LICENSE"
README = "README.md"
STEPS = ("build-debug", "build-release", "tests-debug", "coverage-gate", "tests-release", "package", "package-smoke", "screenshots")
TAGGED = (MIGRATOR, LAYOUT, LICENCE_FILE, README)  # always read from the release tag (git show), never from the working tree


@dataclass(frozen=True)
class Fact:
    key: str
    value: str
    source: str


def _read(repo, rel, what):
    path = Path(repo) / rel
    if not path.is_file():
        raise Refused("the %s is missing: %s" % (what, rel))
    return path.read_text(encoding="utf-8-sig", errors="replace")


def _git(repo):
    """The git executable for this repository; refuses (never falls back to the working tree) when there is none."""
    if not (Path(repo) / ".git").exists():
        raise Refused("%s is not a git checkout: the product facts are read from the tag %s and need git history" % (repo, RELEASE_TAG))
    git = shutil.which("git")
    if git is None:
        raise Refused("git is not installed or not on PATH: the product facts are read from the tag %s, not from the working tree" % RELEASE_TAG)
    return git


def _run(git, repo, *args):
    return subprocess.run([git, "-C", str(repo)] + list(args), capture_output=True)


def _text(data):
    return data.decode("utf-8-sig", errors="replace")


def _check_tag(repo):
    git = _git(repo)
    run = _run(git, repo, "rev-parse", "--verify", "--quiet", "refs/tags/%s" % RELEASE_TAG)
    if run.returncode:
        why = _text(run.stderr).strip()
        raise Refused("the git tag %s does not exist: the facts are those of that release%s" % (RELEASE_TAG, " (git: %s)" % why if why else ""))


def _tagged(repo, rel, what):
    """A product file exactly as the release tag has it (git show), never as the working tree has it."""
    run = _run(_git(repo), repo, "show", "%s:%s" % (RELEASE_TAG, rel))
    if run.returncode:
        raise Refused("the %s (%s) is not in the release tag %s: %s" % (what, rel, RELEASE_TAG, _text(run.stderr).strip()[-200:]))
    return _text(run.stdout)


def _summary(repo):
    """(rows by step, text): the validation summary of the release, every step PASS."""
    text = _read(repo, SUMMARY, "release validation summary")
    rows = {}
    for line in text.splitlines():
        m = re.match(r"^(\S+)\s+(PASS|FAIL|SKIP\w*|\w+)\s+[\d.]+\s*(.*)$", line)
        if m and m.group(1) in STEPS:
            rows[m.group(1)] = (m.group(2), m.group(3).strip())
    for step in STEPS:
        if step not in rows:
            raise Refused("the summary has no %r step: it is not a complete release validation" % step)
        if rows[step][0] != "PASS":
            raise Refused("the summary says %s %s, not PASS" % (step, rows[step][0]))
    return rows


def _tests(rows):
    counts = {}
    for step in ("tests-debug", "tests-release"):
        m = re.search(r"tests (\d+)/(\d+) passed, (\d+) failed", rows[step][1])
        if not m:
            raise Refused("the summary's %s details do not say 'tests N/N passed, 0 failed': %r" % (step, rows[step][1]))
        passed, total, failed = (int(x) for x in m.groups())
        if failed or passed != total:
            raise Refused("%s: %d of %d tests passed, %d failed" % (step, passed, total, failed))
        counts[step] = total
    if counts["tests-debug"] != counts["tests-release"]:
        raise Refused("the Debug and Release test counts do not agree: %d and %d" % (counts["tests-debug"], counts["tests-release"]))
    count = counts["tests-debug"]
    if count != RELEASE_TESTS:
        raise Refused("the summary shows %d tests; release %s has %d (a count from another build, such as the unreleased "
                      "875-test demo build, must never reach the video)" % (count, RELEASE_VERSION, RELEASE_TESTS))
    return str(count)


def _version(rows):
    m = re.search(r"PizzaExpress-(\d+\.\d+\.\d+)-portable\.zip", rows["package-smoke"][1])
    if not m:
        raise Refused("the summary's package-smoke line does not name the portable package")
    if m.group(1) != RELEASE_VERSION:
        raise Refused("the summary is for version %s; the video is about %s" % (m.group(1), RELEASE_VERSION))
    return m.group(1)


def _coverage(rows):
    m = re.search(r"coverage (\d+(?:\.\d+)?)% line rate \(gate (\d+)%\)", rows["coverage-gate"][1])
    if not m:
        raise Refused("the summary's coverage-gate line does not say 'coverage N% line rate (gate N%)'")
    coverage, gate = m.groups()
    if float(coverage) < float(gate):
        raise Refused("coverage %s%% is below its gate %s%%" % (coverage, gate))
    return coverage, gate


def _checks(repo):
    text = _read(repo, DRIVER_LOG, "demo driver log")
    found = re.findall(r"assertions so far: (\d+) PASS, (\d+) FAIL", text)
    if not found:
        raise Refused("the demo driver log has no 'assertions so far: N PASS, N FAIL' line")
    passed, failed = found[-1]
    if int(failed):
        raise Refused("the demo run's last assertions line says %s FAIL" % failed)
    exits = re.findall(r"DemoDriver exit code (\d+)", text)
    if not exits or exits[-1] != "0":
        raise Refused("the demo run did not end with 'DemoDriver exit code 0'")
    return str(int(passed))


def _upgrades(repo):
    text = _tagged(repo, MIGRATOR, "database migrator")
    names = re.findall(r'new Migration\("(\d{4})_\w+"', text)
    if not names:
        raise Refused("no numbered migration statement ('new Migration(\"NNNN_Name\"') in the migrator: its pattern has changed")
    numbers = [int(n) for n in names]
    for want, got in enumerate(numbers, 1):
        if want != got:
            raise Refused("the migrations are not numbered 0001, 0002, ...: %04d is missing before %04d" % (want, got))
    return str(len(numbers))


def _minsize(repo):
    text = _tagged(repo, LAYOUT, "main window layout")
    found = re.findall(r"(?m)^\s*MinimumSize\s*=\s*new Size\(ScaleToDpi\((\d+)\),\s*ScaleToDpi\((\d+)\)\);", text)
    if len(found) != 1:
        raise Refused("expected exactly one 'MinimumSize = new Size(ScaleToDpi(w), ScaleToDpi(h))' statement in the layout; found %d"
                      % len(found))
    return "%sx%s" % found[0]


def _licence(repo):
    text = _tagged(repo, LICENCE_FILE, "licence file")
    if not text.lstrip().startswith("MIT License") or "Permission is hereby granted, free of charge" not in text:
        raise Refused("the LICENSE is not the MIT licence")
    return "MIT"


def _releases_url(repo):
    text = _tagged(repo, README, "README")
    found = re.findall(r"\]\((https://github\.com/[A-Za-z0-9-]+/[A-Za-z0-9._-]+/releases)\)", text)
    if not found:
        raise Refused("the README has no link to the releases page")
    url = found[0]
    run = _run(_git(repo), repo, "remote", "get-url", "origin")
    if run.returncode:
        raise Refused("the git remote 'origin' cannot be read, so the releases link cannot be checked: %s" % _text(run.stderr).strip()[-200:])
    remote = re.sub(r"\.git$", "", _text(run.stdout).strip())
    if not remote or not url.startswith(remote + "/"):
        raise Refused("the README's releases link %s does not belong to the repository's remote %s" % (url, remote))
    return url


def measure_rows(repo):
    """[Fact] for the nine keys, in order, each with the source it was read from."""
    repo = Path(repo)
    _check_tag(repo)
    rows = _summary(repo)
    coverage, gate = _coverage(rows)
    values = {
        "version": (_version(rows), "%s: package-smoke line names PizzaExpress-%s-portable.zip; git tag %s exists"
                    % (SUMMARY, RELEASE_VERSION, RELEASE_TAG)),
        "tests": (_tests(rows), "%s: tests-debug and tests-release rows (N/N passed, 0 failed, equal to the release's %d)"
                  % (SUMMARY, RELEASE_TESTS)),
        "coverage": (coverage, "%s: coverage-gate row (line rate)" % SUMMARY),
        "gate": (gate, "%s: coverage-gate row (gate)" % SUMMARY),
        "checks": (_checks(repo), "%s: the last 'assertions so far' line (0 FAIL), run ended with exit code 0" % DRIVER_LOG),
        "upgrades": (_upgrades(repo), "%s: numbered Migration statements at tag %s" % (MIGRATOR, RELEASE_TAG)),
        "minsize": (_minsize(repo), "%s: MinimumSize = new Size(ScaleToDpi(w), ScaleToDpi(h)) at tag %s" % (LAYOUT, RELEASE_TAG)),
        "licence": (_licence(repo), "%s: first line 'MIT License' at tag %s" % (LICENCE_FILE, RELEASE_TAG)),
        "releases_url": (_releases_url(repo), "%s: the Releases page link (matches the git remote)" % README),
    }
    return [Fact(key, values[key][0], values[key][1]) for key in KEYS]


def measure(repo):
    """{key: value} for the nine facts; raises Refused when any source is missing, not PASS, or not the release's."""
    return {f.key: f.value for f in measure_rows(repo)}


def facts_text(rows):
    lines = ["PASS  %-12s %-44s %s" % (f.key, f.value, f.source) for f in rows]
    return "\n".join(["Facts measured at build time (every number in the video comes from here)", ""] + lines + ["", "ALL PASS"]) + "\n"
