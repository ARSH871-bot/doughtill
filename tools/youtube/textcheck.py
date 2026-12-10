"""textcheck.py: the narration script of the Pizza Express explainer: parsing, spoken form, and every automatic check.

Ported from the owner-approved Aether video engine (say_number, syllables, sentences, tokens, grade, resolve, spoken,
parse_script, spelling and reading checks) and adapted to the Pizza Express design
(docs/superpowers/specs/2026-12-10-youtube-video-design.md, sections 4, 6, 8, 12 and 15).

The script file (script.md) format, one chapter header and then one row per spoken line:

    ## 0 | Hook | 20 s                       chapter number | title | planned length (`20 s` or `0:20`)
    ## 17 | For the curious engineers | 2:00 | engineers     the optional last field marks the engineers' chapter
    c0-1 | Words as spoken, with {tests}. | picture:hook-slips    line id | words | visual cue
    <!-- explains: GST -->                    on the line after the one that explains a plain-words term to the viewer
    <!-- stands for: ... -->                  a note for the reader about what a picture stands for (never spoken)

A visual cue is `picture:<name>` (a drawn scene), `clip:<name>` (real footage of the app, with its clip spec) or
`illustration:<name>` (a drawn mock-up, always labelled "illustration" on screen). The hook is a picture whose name begins
`hook-` (see HOOK_PREFIX). Numbers that the release measured are written as `{placeholders}` (the nine keys of facts.py);
other numbers, prices and codes are written as people write them ("$46.21", "PIZZA10", "15%") and the pronunciation table
(pronounce.txt) and the number rules turn them into what the voice should say.
"""
import functools
import re
import sys
from dataclasses import dataclass
from pathlib import Path

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))
from facts import Refused  # noqa: E402

WORDS_FILE = HERE / "words.txt"
PRONOUNCE_FILE = HERE / "pronounce.txt"

GRADE_MAX, SENTENCE_MAX, AVERAGE_MAX = 7.0, 20, 14.0  # design section 8
WPM_MAX, EFFECTIVE_WPM_MAX, LINE_WARN_WPM = 155, 140, 170  # ruling R-Y5: speech-only per chapter and overall; with the pauses between lines; one line
TOTAL_MAX = 30 * 60.0  # the video is at most 30:00
HOOK_WITHIN, HOOK_PREFIX = 15.0, "hook-"  # the problem is shown (picture named hook-...) within the first 15 seconds
MAIN_LAST_CHAPTER, ENGINEERS_CHAPTER = 16, 17  # chapters 0 to 16 are the main story; 17 is for the curious engineers
GAP, CHAPTER_GAP, LEAD = 0.5, 1.0, 0.3  # seconds of quiet between lines, between chapters, before the first line
CLIP_MIN = 3.2  # a line with real footage keeps its picture on screen at least this long (seconds)
SYLLABLES_PER_SECOND = 3.4  # am_michael at the slowest speed yt allows (0.82), measured over the speech only (no gaps): the best case
FACT_KEYS = ("version", "tests", "coverage", "gate", "checks", "upgrades", "minsize", "licence", "releases_url")
PLACEHOLDER = re.compile(r"\{([a-z_]+)\}")
APP_NAME = re.compile(r"\bPizza ?Express\b", re.I)


# ---------------------------------------------------------------- numbers, syllables, reading grade

ONES = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".split()
TENS = "_ _ twenty thirty forty fifty sixty seventy eighty ninety".split()


def say_number(n):
    """A whole number below a million in words, as a voice says it: 867 is eight hundred sixty-seven."""
    if n < 20:
        return ONES[n]
    if n < 100:
        return TENS[n // 10] + ("-" + ONES[n % 10] if n % 10 else "")
    if n < 1000:
        return ONES[n // 100] + " hundred" + (" " + say_number(n % 100) if n % 100 else "")
    if n < 1000000:
        return say_number(n // 1000) + " thousand" + (" " + say_number(n % 1000) if n % 1000 else "")
    raise Refused("a number of %d is too large to say" % n)


def say_digits(text):
    return " ".join(ONES[int(c)] for c in text if c.isdigit())


def say_decimal(text):
    whole, _, fraction = text.partition(".")
    return say_number(int(whole)) + (" point " + say_digits(fraction) if fraction else "")


def say_money(dollars, cents):
    parts = []
    if dollars or not cents:
        parts.append("%s dollar%s" % (say_number(dollars), "" if dollars == 1 else "s"))
    if cents:
        parts.append("%s cent%s" % (say_number(cents), "" if cents == 1 else "s"))
    return " and ".join(parts)


def syllables(word):
    """Syllables by vowel groups, with the usual silent-e and -ed rules; checked against hand counts in the tests."""
    w = re.sub(r"[^a-z]", "", word.lower())
    if not w:
        return 0
    w = re.sub(r"y(?=[aeiou])", "j", w)  # a y before a vowel is a consonant (everyone)
    count = len(re.findall(r"[aeiouy]+", w))
    if count > 2 and re.search(r"[^aeiouy]ely$", w):  # completely: the e before -ly is silent
        count -= 1
    if count > 1 and w.endswith("e") and not re.search(r"[^aeiouy]le$", w):
        count -= 1
    elif count > 1 and re.search(r"[^aeioutdl]ed$", w):
        count -= 1
    elif count > 1 and re.search(r"[^aeiouyscxzgh]es$", w):
        count -= 1
    return max(count, 1)


def sentences(text):
    return [s for s in re.split(r"(?<=[.!?])\s+", text.strip()) if s]


def tokens(text):
    return re.findall(r"[A-Za-z]+(?:'[A-Za-z]+)*", text)


def grade(text):
    """Flesch-Kincaid school grade: 0.39 words a sentence + 11.8 syllables a word - 15.59."""
    words, count = tokens(text), len(sentences(text))
    if not words or not count:
        return 0.0
    return 0.39 * len(words) / count + 11.8 * sum(syllables(w) for w in words) / len(words) - 15.59


# ---------------------------------------------------------------- the pronunciation table and the spoken form

def load_pronunciation(text):
    """{written form: spoken form} from pronounce.txt lines `written => spoken` (# starts a comment)."""
    table = {}
    for number, raw in enumerate(text.splitlines(), 1):
        row = raw.split("#", 1)[0].strip()
        if not row:
            continue
        written, arrow, said = (part.strip() for part in row.partition("=>"))
        if not arrow or not written or not said:
            raise Refused("pronounce.txt line %d needs 'written => spoken': %r" % (number, raw.strip()))
        if not (written + said).isascii():
            raise Refused("pronounce.txt line %d is not plain ASCII" % number)
        if written in table:
            raise Refused("pronounce.txt line %d: %r is listed twice" % (number, written))
        table[written] = said
    return table


PRONOUNCE = load_pronunciation(PRONOUNCE_FILE.read_text(encoding="ascii")) if PRONOUNCE_FILE.is_file() else {}


def resolve(text, facts):
    """The text with its {placeholders} filled by measured facts; an unknown or unmeasured one is refused."""
    def fill(m):
        value = facts.get(m.group(1))
        if value in (None, ""):
            raise Refused("fact {%s} is not measured" % m.group(1))
        return str(value)
    return PLACEHOLDER.sub(fill, text)


def _table_pattern(table):
    keys = sorted(table, key=len, reverse=True)
    if not keys:
        return None
    return re.compile(r"(?<![A-Za-z0-9])(?:%s)(?![A-Za-z0-9])" % "|".join(re.escape(k) for k in keys))


_MONEY = re.compile(r"\$(\d{1,3}(?:,\d{3})+|\d+)(?:\.(\d{2})(?!\d))?(?!\.?\d)")
_VERSION = re.compile(r"(?<![\w.])(v?)(\d+(?:\.\d+){2,})(?![\w])")
_PERCENT = re.compile(r"(?<![\w.])(\d+(?:\.\d+)?)\s?%")
_SIZE = re.compile(r"\b(\d+)x(\d+)\b")
_DECIMAL = re.compile(r"(?<![\w.])(\d+)\.(\d+)(?![\w])")
_INTEGER = re.compile(r"\d{1,3}(?:,\d{3})+|\d+")


def spoken(text, facts, table=None):
    """What the voice says: placeholders filled, written forms from the pronunciation table, money, percentages, versions,
    sizes and every number in words ("$46.21" is "forty-six dollars and twenty-one cents", "PIZZA10" is "pizza ten")."""
    table = PRONOUNCE if table is None else table
    text = resolve(text, facts)
    pattern = _table_pattern(table)
    if pattern:
        text = pattern.sub(lambda m: table[m.group(0)], text)
    text = _MONEY.sub(lambda m: say_money(int(m.group(1).replace(",", "")), int(m.group(2) or 0)), text)
    text = _VERSION.sub(lambda m: ("version " if m.group(1) else "") + " point ".join(say_digits(p) for p in m.group(2).split(".")), text)
    text = _PERCENT.sub(lambda m: say_decimal(m.group(1)) + " percent", text)
    text = _SIZE.sub(lambda m: "%s by %s" % (say_number(int(m.group(1))), say_number(int(m.group(2)))), text)
    text = _DECIMAL.sub(lambda m: say_decimal("%s.%s" % m.groups()), text)
    return _INTEGER.sub(lambda m: say_number(int(m.group(0).replace(",", ""))), text)


# ---------------------------------------------------------------- the script file

@dataclass(frozen=True)
class Line:
    id: str
    chapter: int
    text: str
    cue: str
    note: str = ""
    explains: tuple = ()

    @property
    def kind(self):
        return self.cue.partition(":")[0]

    @property
    def name(self):
        return self.cue.partition(":")[2]


@dataclass(frozen=True)
class Chapter:
    n: int
    title: str
    target: float  # planned length in seconds
    engineers: bool
    lines: tuple

    @property
    def id(self):
        return "c%d" % self.n


@dataclass(frozen=True)
class Script:
    chapters: tuple
    stray: tuple = ()  # (row number, row) of rows that look like narration lines but did not parse: check_script reports each

    @property
    def lines(self):
        return tuple(l for c in self.chapters for l in c.lines)


# Words and phrases the main chapters (0-16) may not use until that chapter has explained them in everyday words
# (design section 8). Key: the name used in `<!-- explains: ... -->`; value: (pattern, ignore case).
PLAIN = {
    "database": (r"\bdatabases?\b", True), "sqlite": (r"\bSQLite\b", True), "dapper": (r"\bDapper\b", True),
    "migration": (r"\bmigrat(?:e|es|ed|ing|ion|ions)\b", True), "idempotent": (r"\bidempoten\w*", True),
    "hash": (r"\bhash\w*", True), "pbkdf2": (r"\bPBKDF2\b", True), "encryption": (r"\bencrypt\w*", True),
    "unit test": (r"\bunit tests?\b", True), "coverage": (r"\bcoverage\b", True), "ci": (r"\bCI\b", False),
    "pull request": (r"\bpull requests?\b", True), "repository": (r"\brepositor(?:y|ies)\b", True),
    "service": (r"\bservices?\b", True), "winforms": (r"\bWinForms\b", True), ".net": (r"\.NET\b", False),
    "ui automation": (r"\bUI Automation\b", True), "api": (r"\bAPI\b", False), "gst": (r"\bGST\b", False),
}
EXPLANATION_NEEDS = {"gst": r"sales tax"}  # the line that explains GST says it in everyday words: New Zealand's sales tax
_PLAIN_RE = {k: re.compile(p, re.I if ci else 0) for k, (p, ci) in PLAIN.items()}

CHAPTER_HEADER = re.compile(r"^## ")
LINE_START = re.compile(r"^c\d+-\d+ \|")
LOOKS_LIKE_LINE = re.compile(r"^(?:[cC]\s*\d+\s*[-_.:]\s*\d+\b|.*\|)")  # a mistyped narration row: C0-3 | ..., c0-2| ..., a:b | c
LINE = re.compile(r"^(c(\d+)-\d+) \| (.+) \| (\S+)$")
CUE = re.compile(r"^(?:picture|clip|illustration):[a-z0-9][a-z0-9-]*$")
COMMENT = re.compile(r"^<!--\s*(stands for|explains):\s*(.+?)\s*-->$")
TARGET = re.compile(r"^(?:(\d+(?:\.\d+)?)\s*s|(\d+):(\d{2}))$")


def _target(field, number):
    m = TARGET.match(field)
    if not m:
        raise Refused("chapter header on line %d: the target %r must be seconds like '20 s' or minutes like '1:30'" % (number, field))
    seconds = float(m.group(1)) if m.group(1) else int(m.group(2)) * 60 + int(m.group(3))
    if seconds <= 0:
        raise Refused("chapter header on line %d: the target must be more than 0 seconds" % number)
    return seconds


def parse_script(text):
    """Script(chapters=(Chapter(n, title, target, engineers, lines=(Line(id, chapter, text, cue, note, explains)))))."""
    chapters, current, lines = [], None, []

    def close():
        if current is not None:
            if not lines:
                raise Refused("chapter %d has no lines" % current["n"])
            chapters.append(Chapter(current["n"], current["title"], current["target"], current["engineers"], tuple(lines)))

    seen, stray, in_comment = set(), [], 0  # in_comment: the line a comment over several lines began on (0: none)
    for number, raw in enumerate(text.splitlines(), 1):
        row = raw.strip()
        if in_comment:  # the inside of a comment over several lines is not script, but it may not swallow a chapter
            if CHAPTER_HEADER.match(row):
                raise Refused("the comment (<!--) opened on line %d is never closed (-->) before chapter header on line %d" % (in_comment, number))
            in_comment = 0 if "-->" in row else in_comment
            continue
        if CHAPTER_HEADER.match(row):
            parts = [p.strip() for p in row[3:].split(" | ")]
            if len(parts) not in (3, 4) or not parts[0].isdigit() or not parts[1]:
                raise Refused("chapter header on line %d needs '## n | title | target' (and optionally '| engineers'): %r" % (number, row))
            n = int(parts[0])
            expected = len(chapters) + (1 if current is not None else 0)
            if n != expected:
                raise Refused("chapter %d is out of order: chapter %d should come here (line %d)" % (n, expected, number))
            engineers = False
            if len(parts) == 4:
                if parts[3] != "engineers":
                    raise Refused("chapter header on line %d: the last field must be 'engineers' or absent, not %r" % (number, parts[3]))
                engineers = True
            close()
            current, lines = {"n": n, "title": parts[1], "target": _target(parts[2], number), "engineers": engineers}, []
            continue
        c = COMMENT.match(row)
        if c:
            if not lines:
                raise Refused("a comment before any line (line %d)" % number)
            kind, value = c.groups()
            last = lines[-1]
            if kind == "stands for":
                lines[-1] = Line(last.id, last.chapter, last.text, last.cue, value, last.explains)
            else:
                terms = tuple(t.strip().lower() for t in value.split(","))
                for term in terms:
                    if term not in PLAIN:
                        raise Refused("line %d: explains names %r, which is not on the plain-words list (%s)"
                                      % (number, term, ", ".join(sorted(PLAIN))))
                lines[-1] = Line(last.id, last.chapter, last.text, last.cue, last.note, last.explains + terms)
            continue
        if not row or row.startswith("#"):
            continue  # blank rows, the title and markdown headings
        if row.startswith("<!--"):
            in_comment = 0 if "-->" in row else number  # any other comment is for the reader
            continue
        if not LINE_START.match(row):
            if current is not None or LOOKS_LIKE_LINE.match(row):  # before the first chapter only plain notes may stand
                stray.append((number, row))
            continue
        m = LINE.match(row)
        if not m:
            raise Refused("line %s is malformed: it needs 'id | words | cue' (a cue is picture:name, clip:name or illustration:name)"
                          % row.split(" |")[0])
        if current is None:
            raise Refused("line %s comes before any chapter" % m.group(1))
        ident, chapter, words, cue = m.group(1), int(m.group(2)), m.group(3).strip(), m.group(4)
        if ident in seen:
            raise Refused("line id %s is used twice" % ident)
        if chapter != current["n"]:
            raise Refused("line id %s does not belong to chapter %d" % (ident, current["n"]))
        if not CUE.match(cue):
            raise Refused("line %s has an unknown cue %r: use picture:name, clip:name or illustration:name (lower case, digits, hyphens)"
                          % (ident, cue))
        seen.add(ident)
        lines.append(Line(ident, chapter, words, cue))
    if in_comment:
        raise Refused("the comment (<!--) opened on line %d is never closed (-->): everything after it would be dropped" % in_comment)
    close()
    if not chapters:
        raise Refused("the script has no chapters")
    return Script(tuple(chapters), tuple(stray))


# ---------------------------------------------------------------- spelling (one style: New Zealand English)

_IZ_OK = ({p + "siz" + e for p in ("", "re", "over", "under", "down", "up", "out") for e in ("e", "es", "ed", "ing")}
          | {stem + e for stem in ("priz", "seiz", "capsiz") for e in ("e", "es", "ed", "ing")})  # size, prize, seize are the same everywhere
_OUR = "colo|hono|favo|flavo|labo|neighbo|behavio|humo|rumo|harbo|odo|vapo|savo|tumo|armo|rigo|vigo|valo|clamo|glamo|splendo|endeavo"
_CENTRE = "cent|met|lit|theat|fib|calib|sab|somb|spect|lust|meag"
_DOUBLE_L = "travel|cancel|label|model|signal|level|counsel|jewel|marvel|total|fuel|quarrel|dial|equal|channel|tunnel|panel"
_US_FAMILIES = (  # American spelling families: (pattern, New Zealand form)
    (re.compile(r"^(?P<a>.+?)iz(?P<b>e|es|ed|ing|er|ers|ation|ations)$"), r"\g<a>is\g<b>"),  # organize, customizing, authorization
    (re.compile(r"^(?P<a>.+?)yz(?P<b>e|es|ed|ing|er|ers)$"), r"\g<a>ys\g<b>"),  # analyze, paralyzed
    (re.compile(r"^(?P<a>%s)r(?P<b>s|ed|ing|ers?|ite|ites|ful|fully|less|able|ably|al|ally|ists?|hood|hoods)?$" % _OUR), r"\g<a>ur\g<b>"),
    (re.compile(r"^(?P<a>%s)er(?P<b>s|ed|ing)?$" % _CENTRE), lambda m: m.group("a") + {None: "re", "s": "res", "ed": "red", "ing": "ring"}[m.group("b")]),
    (re.compile(r"^(?P<a>%s)(?P<b>ed|ing|er|ers|or|ors|ous)$" % _DOUBLE_L), r"\g<a>l\g<b>"),  # traveling, canceled, labeled, jeweler
    (re.compile(r"^(?P<a>def|off|pret)ense(?P<b>s)?$"), r"\g<a>ence\g<b>"),
    (re.compile(r"^licen(?P<b>se|ses)$"), lambda m: "licence" + ("s" if m.group("b") == "ses" else "")),  # the noun is licence
    (re.compile(r"^(?P<a>catalog|dialog|analog|monolog|prolog|epilog)(?P<b>s|ed|ing)?$"), r"\g<a>ue\g<b>"),
)
_US_PAIRS = {  # irregular American -> New Zealand pairs
    "gray": "grey", "grays": "greys", "grayed": "greyed", "aluminum": "aluminium", "pajamas": "pyjamas", "skeptic": "sceptic",
    "skeptics": "sceptics", "skeptical": "sceptical", "ax": "axe", "cozy": "cosy", "donut": "doughnut", "donuts": "doughnuts",
    "fulfill": "fulfil", "fulfills": "fulfils", "fulfillment": "fulfilment", "enroll": "enrol", "enrolls": "enrols",
    "enrollment": "enrolment", "installment": "instalment", "installments": "instalments", "skillful": "skilful",
    "skillfully": "skilfully", "willful": "wilful", "mold": "mould", "molds": "moulds", "molded": "moulded", "molding": "moulding",
    "moldy": "mouldy", "sulfur": "sulphur", "maneuver": "manoeuvre", "maneuvers": "manoeuvres", "aging": "ageing", "plow": "plough",
    "plows": "ploughs", "jewelry": "jewellery", "esthetic": "aesthetic", "diarrhea": "diarrhoea", "pediatric": "paediatric",
    "anesthetic": "anaesthetic", "fetus": "foetus",
}
_NZ_PAIRS = set(_US_PAIRS.values())


def american_hint(word):
    """The New Zealand spelling of `word` when it is an American one (by family or by pair), else None."""
    low = word.lower()
    if low in _US_PAIRS:
        return _US_PAIRS[low]
    if low in _IZ_OK:
        return None
    for pattern, replacement in _US_FAMILIES:
        m = pattern.match(low)
        if m:
            return replacement(m) if callable(replacement) else pattern.sub(replacement, low)
    return None


def _american_candidates(low):
    """The American spellings a New Zealand spelling would have, to look up in the dictionary."""
    found = [re.sub(r"is(e|es|ed|ing|er|ers|ation|ations)$", r"iz\1", low), re.sub(r"ys(e|es|ed|ing|er|ers)$", r"yz\1", low),
             low.replace("our", "or", 1), re.sub(r"ogue(s|d)?$", r"og\1", low), re.sub(r"^(def|off|pret)ence(s?)$", r"\1ense\2", low),
             re.sub(r"ll(ed|ing|er|ers|or|ors|ous)$", r"l\1", low), re.sub(r"(t|b)ring$", r"\1ering", low)]
    m = re.match(r"^(.+?[tb])re(s|d)?$", low)
    if m:
        found.append(m.group(1) + {None: "er", "s": "ers", "d": "ered"}[m.group(2)])
    return [c for c in found if c != low]


@functools.lru_cache(maxsize=1)
def known_words():
    from spellchecker import SpellChecker
    checker = SpellChecker()
    if WORDS_FILE.is_file():
        checker.word_frequency.load_words(
            w.strip().lower() for w in WORDS_FILE.read_text(encoding="ascii").splitlines() if w.strip() and not w.startswith("#"))
    return checker


def spelling_problems(texts):
    """One spelling style, New Zealand English (design section 15): American families and pairs are refused by pattern
    (organize, customizing, neighbor, honor, meter, theater, traveling, defense, analyze, gray ...); a New Zealand spelling the
    dictionary lacks (customise, neighbour, metre, travelling) passes when its American form is a known word; anything else
    unknown must be on words.txt."""
    checker, bad = known_words(), []
    for text in texts:
        for token in tokens(text):
            if token in PRONOUNCE:
                continue
            for part in token.lower().split("'"):
                if part in ("s", "t", "m", "re", "ve", "ll", "d") or not part:
                    continue
                hint = american_hint(part)
                if hint:
                    bad.append("spelling: %r is American; the video uses one style, New Zealand English (%s)" % (part, hint))
                elif checker.unknown([part]) and part not in _NZ_PAIRS and not any(not checker.unknown([c]) for c in _american_candidates(part)):
                    bad.append("spelling: %r is not in the word list (add it to words.txt on purpose, or fix it)" % token)
    return list(dict.fromkeys(bad))


# ---------------------------------------------------------------- the checks (design sections 4, 8, 12 and 15)

NEGATION = r"\b(not|never|no|nor|without|isn't|cannot|can't|can not|nothing)\b"
ANTI_GOALS = (  # (label, pattern, may be denied: "not certified" is fine)
    ("875 (the unreleased demo build)", r"\b875\b", False),
    ("secure", r"\bsecure[dly]*\b", True), ("unhackable", r"\bunhackable\b", False), ("100%", r"100\s?%", False),
    ("certification", r"\bcertif\w*", True), ("guarantee", r"\bguarantee\w*", True), ("warranty", r"\bwarrant(?:y|ies)\b", True),
    ("production use", r"\bproduction\b", True), ("a claim that it never fails", r"\b(?:never\s+(?:fail\w*|break\w*|crash\w*)|cannot fail|"
     r"always works|bulletproof|foolproof|unbreakable)\b", False),
    ("tax or legal advice", r"\b(?:tax|legal)(?: or (?:tax|legal))? advice\b", True),
    ("real shops using it", r"\b(?:real|other|many|local) (?:shops|stores|restaurants|businesses) (?:use|uses|using|run|runs|trust)\b", True),
    ("user numbers", r"\b(?:used by\s+)?(?:\d[\d,]*|thousands of|hundreds of|dozens of)\s+(?:shops?|stores?|users?|customers?|downloads?|"
     r"installs?|businesses|owners)\b", True),
)
HIRING = r"\b(?:employers?|recruiters?|hiring|interviews?|portfolio|resume|CV)\b"
TOOLS = r"(?i:\bclaude\b|\banthropic\b|\bchatgpt\b|\bopenai\b|\bcopilot\b|\bcodex\b|\bgemini\b|artificial intelligence|vibe[- ]cod\w*)|\b(?:AI|GPT|LLM)\b"
ONE_WORD = (("basket", "cart"), ("trolley", "cart"), ("VAT", "GST"), ("invoice", "receipt"))  # one word for one thing (section 15)
ALL_CAPS = re.compile(r"(?<![A-Za-z0-9])[A-Z][A-Z0-9]+(?![A-Za-z0-9])")
UNSAID = re.compile(r"[0-9$%&@#*=<>/\\|~^{}\[\]]")


def negated(flat, start):
    return bool(re.search(NEGATION, re.split(r"[.!?]", flat[max(0, start - 40):start])[-1], re.I))


def estimate_speech_seconds(spoken_text):
    """How long the voice speaks a text, from its syllables: the speech only, never the gaps (the same definition as the
    measured figure of yt.pace_problems, which divides words by the sum of each line's audio)."""
    return sum(syllables(w) for w in tokens(spoken_text)) / SYLLABLES_PER_SECOND


def words_a_minute(words, speech_seconds):
    return words / speech_seconds * 60.0 if speech_seconds else 0.0


def timeline(lines, seconds):
    """Entries (dicts) for the lines: each starts when the one before has been said, plus a gap (a longer one between
    chapters, and long enough after a line with real footage for it to be read). `seconds` maps a line id to how long it
    takes to say (measured audio in yt.py, an estimate in check_script): one definition of the timeline for both."""
    entries, t = [], LEAD
    for i, line in enumerate(lines):
        if i:
            gap = CHAPTER_GAP if line.chapter != lines[i - 1].chapter else GAP
            if lines[i - 1].cue.startswith("clip:"):
                gap = max(gap, CLIP_MIN - (entries[-1]["said"] - entries[-1]["start"]))
            t += gap
        said = t + seconds[line.id]
        entries.append({"id": line.id, "chapter": line.chapter, "text": line.text, "cue": line.cue,
                        "start": round(t, 3), "said": round(said, 3)})
        t = said
    return entries


def effective_wpm(entries, words):
    """Words a minute over the whole narration including the pauses between lines (first line's start to last line's end)."""
    return words_a_minute(words, entries[-1]["said"] - entries[0]["start"]) if entries else 0.0


def reading_problems(lines, facts, grade_max=GRADE_MAX, exempt=frozenset()):
    """Design section 8: at most 20 words a sentence everywhere; outside the engineers' chapter an average of at most 14
    words and a reading grade of at most 7. `exempt` holds the chapter numbers of engineers' chapters."""
    bad, main = [], []
    for line in lines:
        said = spoken(line.text, facts)
        for s in sentences(said):
            n = len(tokens(s))
            if n > SENTENCE_MAX:
                bad.append("sentence of %d words in %s (at most %d): %r" % (n, line.id, SENTENCE_MAX, s[:60]))
        if line.chapter not in exempt:
            main.append(said)
    flat = " ".join(main)
    sents = sentences(flat)
    if sents:
        average = sum(len(tokens(s)) for s in sents) / len(sents)
        if average > AVERAGE_MAX:
            bad.append("the main story averages %.1f words a sentence (at most %.0f)" % (average, AVERAGE_MAX))
        g = grade(flat)
        if g > grade_max:
            bad.append("the main story reads at grade %.1f (at most %.0f)" % (g, grade_max))
    return bad


def _plain_word_problems(script, text):
    bad = []
    for chapter in script.chapters:
        if chapter.engineers:
            continue
        explained = {}
        for i, line in enumerate(chapter.lines):
            for term in line.explains:
                explained.setdefault(term, i)
        for term, pattern in _PLAIN_RE.items():
            hits = [i for i, l in enumerate(chapter.lines) if pattern.search(text[l.id])]
            if not hits:
                continue
            first = chapter.lines[hits[0]]
            if term not in explained:
                bad.append("plain word %r in %s is never explained in chapter %d: say what it means in everyday words first, "
                           "then mark that line <!-- explains: %s -->" % (term, first.id, chapter.n, term))
                continue
            at = chapter.lines[explained[term]]
            if hits[0] < explained[term]:
                bad.append("plain word %r is used in %s before it is explained (the explanation is in %s)" % (term, first.id, at.id))
            need = EXPLANATION_NEEDS.get(term)
            if need and not re.search(need, text[at.id], re.I):
                bad.append("plain word %r: its explaining line %s must say %r" % (term, at.id, need))
    return bad


def _hook_problems_estimated(script, text):
    first = script.chapters[0]
    hook = next((i for i, l in enumerate(first.lines) if l.name.startswith(HOOK_PREFIX)), None)
    if hook is None:
        return ["hook: chapter 0 needs a line whose picture is named %s... showing a problem every shop worker knows" % HOOK_PREFIX]
    bad, t = [], LEAD
    for i, line in enumerate(first.lines[:hook + 1]):
        t += (GAP if i else 0) + estimate_speech_seconds(spoken(text[line.id], {}))
        if APP_NAME.search(text[line.id]):
            bad.append("hook: the app is named in %s before the problem is shown (the first %s line is %s)"
                       % (line.id, HOOK_PREFIX, first.lines[hook].id))
            break
    else:
        if t > HOOK_WITHIN:
            bad.append("hook: the problem is not shown within the first %d seconds (about %.0f s by estimate)" % (HOOK_WITHIN, t))
    return bad


def check_script(script, facts):
    """Every automatic check of the script text (design sections 4, 8, 12, 15); [] means the next step may begin."""
    bad, lines = [], script.lines
    dropped = ["script row %d looks like narration but is not 'cN-M | words | cue', so it would be dropped from the video: %r"
               % (number, row[:70]) for number, row in script.stray]
    for l in lines:
        for key in PLACEHOLDER.findall(l.text):
            if key not in FACT_KEYS:
                bad.append("unknown placeholder {%s} in %s (the facts are: %s)" % (key, l.id, ", ".join(FACT_KEYS)))
            elif not facts.get(key):
                bad.append("fact {%s} in %s could not be measured; the script cannot be built on it" % (key, l.id))
            elif key == "releases_url":
                bad.append("the web address {releases_url} in %s cannot be narrated: say 'the releases page' "
                           "(the address belongs on screen and in the description)" % l.id)
    if bad:
        return dropped + bad
    text = {l.id: resolve(l.text, facts) for l in lines}
    flat = re.sub(r"\s+", " ", " ".join(text.values()))
    exempt = frozenset(c.n for c in script.chapters if c.engineers)

    for l in lines:
        t = text[l.id]
        if not re.search(r"[.!?]$", t.rstrip()):
            bad.append("line %s does not end with a full stop, ? or !" % l.id)
        for label, pattern, deniable in ANTI_GOALS:
            for m in re.finditer(pattern, t, re.I):
                if not (deniable and negated(t, m.start())):
                    bad.append("anti-goal %r in %s (design section 4)" % (label, l.id))
        for m in re.finditer(HIRING, t, re.I):
            bad.append("hiring or interview framing %r in %s (the audience is everyone)" % (m.group(0), l.id))
        for m in re.finditer(TOOLS, t):
            bad.append("a tool that wrote the code is named: %r in %s (neither claimed nor denied)" % (m.group(0), l.id))
        for wrong, right in ONE_WORD:
            if re.search(r"\b%s\b" % wrong, t, re.I):
                bad.append("one word for one thing: %r in %s (the video says %r)" % (wrong, l.id, right))
        plain = PLACEHOLDER.sub("", l.text)
        for key, value in facts.items():
            if value and len(value) >= 2 and not value.isalpha() and "/" not in value:
                if re.search(r"(?<![\d.$])v?%s(?!\d|\.\d)" % re.escape(value), plain):
                    bad.append("the measured fact %r is written by hand in %s: write {%s} so it follows the release" % (value, l.id, key))
        for word in ALL_CAPS.findall(t):
            if word not in PRONOUNCE:
                bad.append("pronunciation: %r in %s is written in capitals; add how to say it to pronounce.txt" % (word, l.id))
        left = UNSAID.findall(spoken(l.text, facts))
        if left:
            bad.append("spoken form of %s still holds %s that the voice cannot say (write money as $46.21, sizes as 1000x640)"
                       % (l.id, " ".join(sorted(set(left)))))

    bad += _plain_word_problems(script, text)
    bad += spelling_problems(text.values())
    bad += reading_problems(lines, facts, GRADE_MAX, exempt)

    all_words, all_seconds, est = 0, 0.0, {}  # estimates of the two pace gates (yt.pace_problems and yt.effective_problems measure them)
    for c in script.chapters:
        heard = {l.id: spoken(l.text, facts) for l in c.lines}
        est.update({i: estimate_speech_seconds(h) for i, h in heard.items()})
        words, seconds = sum(len(tokens(h)) for h in heard.values()), sum(est[i] for i in heard)
        all_words, all_seconds = all_words + words, all_seconds + seconds
        wpm = words_a_minute(words, seconds)
        if wpm > WPM_MAX:
            bad.append("chapter %d: about %.0f words a minute of speech by estimate (%d words in %.0f s of speech, gaps not counted; at "
                       "most %d)" % (c.n, wpm, words, seconds, WPM_MAX))
    if words_a_minute(all_words, all_seconds) > WPM_MAX:
        bad.append("the narration is about %.0f words a minute of speech by estimate (at most %d)" % (words_a_minute(all_words, all_seconds), WPM_MAX))
    effective = effective_wpm(timeline(lines, est), all_words)
    if effective > EFFECTIVE_WPM_MAX:
        bad.append("the narration is about %.0f words a minute by estimate including the pauses between lines (at most %d)"
                   % (effective, EFFECTIVE_WPM_MAX))
    planned = sum(c.target for c in script.chapters)
    if planned > TOTAL_MAX:
        bad.append("the chapters are planned at %d:%02d in all; the video is at most 30:00" % (planned // 60, planned % 60))

    main = [c for c in script.chapters if not c.engineers]
    for label, chapter in (("first", script.chapters[0]), ("last", main[-1] if main else script.chapters[-1])):
        if "Arsh" not in " ".join(text[l.id] for l in chapter.lines):
            bad.append('"Arsh" must be said in the %s chapter (chapter %d)' % (label, chapter.n))
    bad += _hook_problems_estimated(script, text)
    return list(dict.fromkeys(dropped + bad))


def full_script_problems(script):
    """What only the finished script must satisfy: chapters 0 to 16 all present, 17 (optional) flagged for engineers,
    and chapter 1 saying the app is not connected to the PizzaExpress restaurants (design sections 4 and 6)."""
    bad, have = [], {c.n: c for c in script.chapters}
    for n in range(MAIN_LAST_CHAPTER + 1):
        if n not in have:
            bad.append("chapter %d is missing (the video needs chapters 0 to %d)" % (n, MAIN_LAST_CHAPTER))
    for n, c in have.items():
        if n > ENGINEERS_CHAPTER:
            bad.append("chapter %d is beyond the last chapter (%d)" % (n, ENGINEERS_CHAPTER))
        elif (n == ENGINEERS_CHAPTER) != c.engineers:
            bad.append("chapter %d %s be marked 'engineers'" % (n, "must" if n == ENGINEERS_CHAPTER else "must not"))
    if 1 in have:
        said = " ".join(l.text for l in have[1].lines)
        if not re.search(r"\bnot (?:connected|related|part)\b[^.!?]*restaurants?\b", said, re.I):
            bad.append("chapter 1 must say the app is not connected to the PizzaExpress restaurants")
    return bad
