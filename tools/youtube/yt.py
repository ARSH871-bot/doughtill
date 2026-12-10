"""yt.py: builds the YouTube explainer of Pizza Express (design: docs/superpowers/specs/2026-12-10-youtube-video-design.md).

Run it with the builder's Python (the yt-env reused from the Aether folder), from the repository root:

    <yt-env python> -I tools/youtube/yt.py facts                  measure the nine facts of release v2.82.0; write facts-check.txt
    <yt-env python> -I tools/youtube/yt.py voice                  speak a 3-line sample offline (checks money, codes and names)
    <yt-env python> -I tools/youtube/yt.py script [--file F] [--partial]
                                                                  check script.md, speak it, write the report and the timeline

Later tasks add `preview <chapter>`, `build` and `check <folder>`. Outputs go under artifacts/youtube/ (git-ignored); the
voice is spoken by voice.py in the voice environment (a separate Python) with the model hash checked and the network shut.
Ported from the owner-approved Aether engine: trimmed, speech_seconds, adapted_speed, speak_paced, timeline, silence_problems,
hook_problems, assemble; the facts, text checks and voice cache are in facts.py, textcheck.py and voice.py.
"""
import math
import sys
import wave
from array import array
from pathlib import Path

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))
import facts  # noqa: E402
import textcheck  # noqa: E402
import voice  # noqa: E402

Refused = facts.Refused
REPO = HERE.parent.parent
OUT_ROOT = REPO / "artifacts" / "youtube"
VOICE_CACHE = OUT_ROOT / "voice-cache"
SCRIPT = HERE / "script.md"

VOICE, SPEED = voice.VOICE, 0.9  # Kokoro am_michael at a natural pace; a line is slowed only as much as it needs (see adapted_speed)
GAP, CHAPTER_GAP, LEAD, CLIP_MIN = textcheck.GAP, textcheck.CHAPTER_GAP, textcheck.LEAD, textcheck.CLIP_MIN  # one timeline model, in textcheck
RUSH_WPS, SPEED_FLOOR = textcheck.WPM_MAX / 60.0, 0.82  # the 155-a-minute gate in words a second; a line above it is spoken again, slower, never below 0.82
LEAD_PAD, EDGE_PAD, QUIET, FADE = 0.01, 0.06, 300, 0.01  # seconds of quiet kept before and after a line; a sample this quiet (of 32767) is silence
MAX_SILENCE = 2.0  # design section 15: no silence longer than 2 s without movement on screen
WPM_MAX, EFFECTIVE_WPM_MAX, LINE_WARN_WPM, TOTAL_MAX = textcheck.WPM_MAX, textcheck.EFFECTIVE_WPM_MAX, textcheck.LINE_WARN_WPM, textcheck.TOTAL_MAX

VOICE_SAMPLE = (  # the hard written forms: names, money, codes, tax, PIN, the smallest window
    ("s1", "Hi, I'm Arsh. This is Pizza Express, a free till app for small pizza shops."),
    ("s2", "With PIZZA10 the total is $46.21, with GST. Pay $50 and get $3.79 back."),
    ("s3", "Enter your PIN to open the till. It fits a screen as small as 1000x640."),
)


def mmss(seconds):
    return "%d:%02d" % (int(seconds // 60), int(seconds % 60))


# ---------------------------------------------------------------- the voice: lengths, edges, pace

def wav_seconds(path):
    with wave.open(str(path)) as w:
        return w.getnframes() / w.getframerate()


def trimmed(path):
    """(rate, frames) of a spoken line with its quiet edges cut to a short pad and a 10 ms fade at each end."""
    with wave.open(str(path)) as w:
        rate, raw = w.getframerate(), w.readframes(w.getnframes())
    samples = array("h")
    samples.frombytes(raw)
    first = next((i for i, s in enumerate(samples) if abs(s) > QUIET), 0)
    last = next((i for i in range(len(samples) - 1, -1, -1) if abs(samples[i]) > QUIET), len(samples) - 1)
    lead, tail = int(LEAD_PAD * rate), int(EDGE_PAD * rate)
    body = samples[max(0, first - lead):min(len(samples), last + tail + 1)]
    fade = int(FADE * rate)
    for i in range(min(fade, len(body))):
        gain = i / fade
        body[i] = int(body[i] * gain)
        body[-1 - i] = int(body[-1 - i] * gain)
    return rate, body.tobytes()


def speech_seconds(path):
    rate, frames = trimmed(path)
    return len(frames) / 2 / rate


def adapted_speed(words, seconds, base, cap=None):
    """The speed a line is spoken at: `base` unless the voice rushes it (more than RUSH_WPS words a second of speech), then just
    slow enough to meet the cap, rounded down so it is never left just over, and never below SPEED_FLOOR (a line that still
    exceeds the cap at the floor is only a warning, see line_pace_warnings, not a reason to slow the voice further)."""
    cap = cap or RUSH_WPS
    rate = words / seconds if seconds else 0.0
    if rate <= cap:
        return base
    return max(math.floor(base * cap / rate * 100) / 100, SPEED_FLOOR)


def pace_lines(lines, out, voice_name=VOICE, speed=SPEED, runner=None):
    """({id: wav path}, {id: speed used}) for every (id, spoken text): spoken at the base speed; a rushed line is spoken again,
    slower, as little as it needs (up to three passes, each measured), never below SPEED_FLOOR."""
    lines = list(lines)
    text_of = dict(lines)
    paths = voice.speak(lines, out, voice_name, speed, runner)
    speeds = {ident: speed for ident, _ in lines}
    for _ in range(3):
        slower = {}
        for ident, text in lines:
            new = adapted_speed(len(textcheck.tokens(text)), speech_seconds(paths[ident]), speeds[ident])
            if new < speeds[ident]:
                slower.setdefault(new, []).append(ident)
        if not slower:
            break
        for new, idents in sorted(slower.items()):
            paths.update(voice.speak([(i, text_of[i]) for i in idents], out, voice_name, new, runner))
            speeds.update({i: new for i in idents})
    return paths, speeds


def speak_paced(lines, out, voice_name=VOICE, speed=SPEED, runner=None):
    """{id: wav path}: see pace_lines."""
    return pace_lines(lines, out, voice_name, speed, runner)[0]


# ---------------------------------------------------------------- the timeline

timeline = textcheck.timeline  # the same timeline the script check estimates with


def silence_problems(entries):
    bad = []
    for i, e in enumerate(entries[1:], 1):
        quiet = e["start"] - entries[i - 1]["said"]
        if quiet > MAX_SILENCE + 0.001:
            bad.append("a silence of %.1f s before line %s (at most %.1f)" % (quiet, e["id"], MAX_SILENCE))
    return bad


def hook_problems(entries, within=textcheck.HOOK_WITHIN):
    """Design section 8: the first 15 seconds show a problem every shop worker recognises (the line showing it is over by then)."""
    shown = [e for e in entries if e["cue"].partition(":")[2].startswith(textcheck.HOOK_PREFIX)]
    if not shown or shown[0]["said"] > within:
        return ["hook: the problem (a %s... picture) is not shown within the first %d seconds" % (textcheck.HOOK_PREFIX, within)]
    return []


def length_problems(total):
    return ["the whole video lasts %s; at most %s" % (mmss(total), mmss(TOTAL_MAX))] if total > TOTAL_MAX + 0.001 else []


def speech_pace(lines, said, seconds):
    """{chapter: (words, speech seconds, words a minute), "all": (...)}: words divided by the time the voice is speaking (the
    sum of each line's spoken audio), never by the length of the timeline, so the gaps and the footage holds do not lower it."""
    table = {}
    for line in lines:
        words, spoken_s = table.get(line.chapter, (0, 0.0))
        table[line.chapter] = (words + len(textcheck.tokens(said[line.id])), spoken_s + seconds[line.id])
    table["all"] = (sum(w for w, _ in table.values()), sum(s for _, s in table.values()))
    return {k: (w, s, textcheck.words_a_minute(w, s)) for k, (w, s) in table.items()}


def line_pace_warnings(lines, said, seconds, speeds):
    """WARNINGS (listed in the script report, never failing the build): a single line above 170 words a minute of speech after
    the voice was slowed as far as it may go (SPEED_FLOOR). Lines up to 170 are fine; the gates are per chapter and overall."""
    bad = []
    for line in lines:
        wpm = textcheck.words_a_minute(len(textcheck.tokens(said[line.id])), seconds[line.id])
        if wpm > LINE_WARN_WPM:
            bad.append("line %s speaks at %.0f words a minute at speed %.2f (above %d): consider fewer or longer words, a comma, or "
                       "splitting it" % (line.id, wpm, speeds[line.id], LINE_WARN_WPM))
    return bad


def effective_problems(entries, said):
    """Ruling R-Y5: the whole narration at most 140 words a minute including the pauses between lines (and the footage holds)."""
    words = sum(len(textcheck.tokens(said[e["id"]])) for e in entries)
    wpm = textcheck.effective_wpm(entries, words)
    if wpm > EFFECTIVE_WPM_MAX:
        return ["the whole narration runs at %.0f words a minute including the pauses between lines (%d words in %.1f s); at most %d"
                % (wpm, words, entries[-1]["said"] - entries[0]["start"], EFFECTIVE_WPM_MAX)]
    return []


def pace_problems(lines, said, seconds):
    """Ruling R-Y5: speech at most 155 words a minute, per chapter and overall (measured over the speech only)."""
    bad = []
    for key, (words, speech, wpm) in speech_pace(lines, said, seconds).items():
        if wpm > WPM_MAX:
            bad.append("%s: the voice speaks %.0f words a minute (%d words in %.1f s of speech, gaps not counted); at most %d"
                       % ("the whole narration" if key == "all" else "chapter %d" % key, wpm, words, speech, WPM_MAX))
    return bad


def assemble(entries, wavs, out):
    """One WAV of the whole script: each line at its time, silence between (24,000 Hz mono, as the voice makes it)."""
    rate, data, t = None, bytearray(), 0.0
    for e in entries:
        rate, frames = trimmed(wavs[e["id"]])
        gap = int(round((e["start"] - t) * rate))
        data += b"\x00\x00" * gap + frames
        t = e["start"] + len(frames) / 2 / rate
    with wave.open(str(out), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(bytes(data))
    return t


def reading_copy(script, entries, fact_values):
    """script-plain.md: only the words, by chapter, for the owner to read; nothing about pictures."""
    out = ["# Pizza Express, explained for everyone: the words, as they will be spoken", "",
           "Numbers are measured facts. Times are from the spoken version (`script-read.wav`).", ""]
    for c in script.chapters:
        mine = [e for e in entries if e["chapter"] == c.n]
        out += ["## %d. %s (%s)" % (c.n, c.title, mmss(mine[0]["start"])), ""]
        out += ["- %s" % textcheck.resolve(e["text"], fact_values) for e in mine] + [""]
    return "\n".join(out)


# ---------------------------------------------------------------- the commands

def current_facts():
    return facts.measure_rows(REPO)


def command_facts():
    try:
        rows = current_facts()
    except Refused as e:
        print("PROBLEM", e)
        return 1
    OUT_ROOT.mkdir(parents=True, exist_ok=True)
    (OUT_ROOT / "facts-check.txt").write_text(facts.facts_text(rows), encoding="ascii")
    print(facts.facts_text(rows), end="")
    return 0


def command_voice(args):
    """Speak the 3-line sample offline: the check for money, codes and names, and the proof of hash check and network off."""
    try:
        values = {f.key: f.value for f in current_facts()}
    except Refused as e:
        print("PROBLEM", e)
        return 1
    lines = [(i, textcheck.spoken(t, values)) for i, t in VOICE_SAMPLE]
    folder = OUT_ROOT / "voice-sample"
    folder.mkdir(parents=True, exist_ok=True)
    try:
        paths, speeds = pace_lines(lines, VOICE_CACHE)
    except Refused as e:
        print("PROBLEM", e)
        return 1
    for (i, written), (_, said) in zip(VOICE_SAMPLE, lines):
        wav = folder / ("%s.wav" % i)
        wav.write_bytes(paths[i].read_bytes())
        speech = speech_seconds(wav)
        wpm = textcheck.words_a_minute(len(textcheck.tokens(said)), speech)
        print("%s  %.2f s  %s speed %.2f  %.0f words a minute of speech%s\n    written: %s\n    spoken : %s"
              % (wav, wav_seconds(wav), VOICE, speeds[i], wpm, "  WARNING above %d" % LINE_WARN_WPM if wpm > LINE_WARN_WPM else "",
                 written, said))
    log = (VOICE_CACHE / "voice.log")
    if log.is_file():
        print("voice log (%s), last lines:" % log)
        print("\n".join("    " + l for l in log.read_text(encoding="ascii", errors="replace").splitlines()[-6:]))
    return 0


def command_script(args):
    path, partial = SCRIPT, "--partial" in args
    if "--file" in args:
        path = Path(args[args.index("--file") + 1])
    if not path.is_file():
        print("PROBLEM the script is missing: %s" % path)
        return 1
    try:
        rows = current_facts()
        values = {f.key: f.value for f in rows}
        script = textcheck.parse_script(path.read_text(encoding="ascii"))
    except (Refused, UnicodeDecodeError) as e:
        print("PROBLEM", e)
        return 1
    found = textcheck.check_script(script, values) + ([] if partial else textcheck.full_script_problems(script))
    if found:
        print("\n".join("PROBLEM " + b for b in found), "\n%d problems" % len(found), sep="\n")
        return 1
    folder = OUT_ROOT / "script"
    folder.mkdir(parents=True, exist_ok=True)
    lines = script.lines
    said = {l.id: textcheck.spoken(l.text, values) for l in lines}
    paths, speeds = pace_lines(sorted(said.items()), VOICE_CACHE)
    seconds = {i: speech_seconds(p) for i, p in paths.items()}
    entries = timeline(lines, seconds)
    total = assemble(entries, paths, folder / "script-read.wav")
    pace = speech_pace(lines, said, seconds)
    effective = textcheck.effective_wpm(entries, pace["all"][0])
    report = ["Script read: %s, voice %s at speed %s" % (mmss(total), VOICE, SPEED), "",
              "%d words, %.1f s of speech, %.0f words a minute of speech (gaps not counted; at most %d), planned %s"
              % (pace["all"][0], pace["all"][1], pace["all"][2], WPM_MAX, mmss(sum(c.target for c in script.chapters))),
              "effective rate including the pauses between lines: %.0f words a minute in %.1f s (at most %d)"
              % (effective, entries[-1]["said"] - entries[0]["start"], EFFECTIVE_WPM_MAX), ""]
    for c in script.chapters:
        mine = [e for e in entries if e["chapter"] == c.n]
        report.append("chapter %2d %-30s %5.1f s (planned %3.0f s)  %3d words in %5.1f s of speech = %3.0f a minute  %2d lines"
                      % (c.n, c.title, mine[-1]["said"] - mine[0]["start"], c.target, pace[c.n][0], pace[c.n][1], pace[c.n][2], len(mine)))
    report += ["", "line      words  speech s  words a minute  speed used"]
    for l in lines:
        n, s = len(textcheck.tokens(said[l.id])), seconds[l.id]
        report.append("%-8s %5d  %8.2f  %14.0f  %10.2f%s" % (l.id, n, s, textcheck.words_a_minute(n, s), speeds[l.id],
                                                          "  WARNING above %d" % LINE_WARN_WPM if textcheck.words_a_minute(n, s) > LINE_WARN_WPM else ""))
    problems = (length_problems(total) + pace_problems(lines, said, seconds) + effective_problems(entries, said)
                + silence_problems(entries) + hook_problems(entries))
    warnings = line_pace_warnings(lines, said, seconds, speeds)
    (folder / "script-plain.md").write_text(reading_copy(script, entries, values), encoding="ascii")
    report += [""] + ["WARNING " + w for w in warnings] + ["%d warnings (listed, never failing)" % len(warnings)]
    report += [""] + ["PROBLEM " + p for p in problems] + ["%d problems" % len(problems)]
    (folder / "script-report.txt").write_text("\n".join(report) + "\n", encoding="ascii")
    print("\n".join(report))
    return 1 if problems else 0


def main(argv):
    mode, rest = (argv[1] if len(argv) > 1 else ""), argv[2:]
    if mode == "facts" and not rest:
        return command_facts()
    if mode == "voice":
        return command_voice(rest)
    if mode == "script":
        return command_script(rest)
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
