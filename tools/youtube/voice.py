"""voice.py: the offline Kokoro voice (am_michael) for the Pizza Express explainer.

Two halves in one file, so the cache key and the runner can never drift apart:

  * the runner, executed by the voice environment's Python (a separate Python, read-only reuse of the Aether folder):

        <voice-env python> -I tools/youtube/voice.py batch JOB.json      speak a list of {"text","voice","speed","out"}
        <voice-env python> -I tools/youtube/voice.py phonemes JOB.json   the phonemes Kokoro will say for a list of texts
        <voice-env python> -I tools/youtube/voice.py offline             prove the network is shut

    It runs offline: every network call is refused before the model is loaded, and the model files must match the sha256
    sums recorded in voice-model/SHA256SUMS.txt or nothing is spoken. One WAV per text: 16-bit mono, 24,000 Hz.

  * speak(lines, out, voice, speed): called from the builder's Python; caches one WAV per (text, voice, speed, engine, model)
    under `out`, starts the runner only for texts not yet cached, and keeps the runner's log (model hash check, network
    off, one line per WAV) in out/voice.log.

Everything here is standard library; numpy and kokoro_onnx are imported only inside the voice environment.
"""
import hashlib
import json
import os
import socket
import subprocess
import sys
import wave
from datetime import datetime
from pathlib import Path

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))
from facts import Refused  # noqa: E402

# The Aether folder is reused by path, read-only: its voice environment and its hash-checked model. Nothing is written there.
AETHER_HOME = Path(os.environ.get("PE_YT_AETHER_HOME") or (Path.home() / "Aether" / ".ci-results" / "interview"))
VOICE_PYTHON = AETHER_HOME / "voice-env" / "Scripts" / "python.exe"
MODEL_DIR = AETHER_HOME / "voice-model"
MODEL, VOICES, MODEL_SUMS = MODEL_DIR / "kokoro-v1.0.onnx", MODEL_DIR / "voices-v1.0.bin", MODEL_DIR / "SHA256SUMS.txt"

VOICE, ENGINE, LANG = "am_michael", "kokoro-onnx 0.6.1, model kokoro-v1.0", "en-us"

for _name in ("HF_HUB_OFFLINE", "TRANSFORMERS_OFFLINE", "HF_DATASETS_OFFLINE"):
    os.environ[_name] = "1"  # the libraries' own offline setting, in case any is loaded


# ---------------------------------------------------------------- the runner (voice environment)

def shut_network():
    """Refuse every network call in this process (the speech code needs none)."""
    def refuse(*args, **kwargs):
        raise OSError("network is shut: the voice runs offline")
    socket.socket.connect = refuse
    socket.socket.connect_ex = refuse
    socket.create_connection = refuse
    socket.getaddrinfo = refuse


def prove_network_off():
    """A real connection attempt, which must be refused; the line printed is the proof kept in the log."""
    try:
        socket.create_connection(("example.com", 80), timeout=3)
    except OSError as err:
        return "network off: a connection attempt was refused (%s)" % err
    raise SystemExit("the network is NOT off; nothing spoken")


def file_sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def check_model(sums=MODEL_SUMS, files=(MODEL, VOICES)):
    """The model's files must be the ones recorded in SHA256SUMS.txt; returns the names checked."""
    recorded = dict(line.split()[::-1] for line in Path(sums).read_text(encoding="utf-8").splitlines()
                    if line.strip() and not line.startswith("#"))
    names = []
    for path in files:
        path = Path(path)
        want = recorded.get(path.name)
        if want is None or file_sha256(path) != want:
            raise SystemExit("model file %s does not match its recorded sha256; nothing spoken" % path.name)
        names.append(path.name)
    return names


def write_wav(path, samples, rate):
    import numpy as np
    pcm = (np.clip(samples, -1.0, 1.0) * 32767.0).astype("<i2")
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(pcm.tobytes())


def batch(job_file):
    jobs = json.loads(Path(job_file).read_text(encoding="ascii"))
    shut_network()
    print(prove_network_off())
    names = check_model()
    print("model hash check: %s match SHA256SUMS.txt (%s)" % (" and ".join(names), MODEL_SUMS.name))
    from kokoro_onnx import Kokoro
    kokoro = Kokoro(str(MODEL), str(VOICES))
    for j in jobs:
        samples, rate = kokoro.create(j["text"], voice=j["voice"], speed=float(j.get("speed", 1.0)), lang=LANG)
        write_wav(j["out"], samples, rate)
        print("%s  %.2f s  %s  speed %s" % (j["out"], len(samples) / rate, j["voice"], j.get("speed", 1.0)))


def phonemes_batch(job_file):
    texts = json.loads(Path(job_file).read_text(encoding="ascii"))
    shut_network()
    from kokoro_onnx.tokenizer import Tokenizer
    tokenizer = Tokenizer()
    print(json.dumps({t: tokenizer.phonemize(t, LANG) for t in texts}))  # ASCII-escaped JSON


def offline():
    shut_network()
    try:
        socket.create_connection(("example.com", 80), timeout=3)
    except OSError as err:
        print("refused:", err)
        return 0
    print("NOT refused")
    return 1


# ---------------------------------------------------------------- the cache and the call (builder's Python)

def model_sha():
    """The recorded sha256 of the model: part of every cache key, so a different model never reuses a spoken line."""
    return next(l.split()[0] for l in MODEL_SUMS.read_text(encoding="utf-8").splitlines() if l.strip().endswith("kokoro-v1.0.onnx"))


def voice_key(text, voice=VOICE, speed=1.0):
    """The cache name of one spoken line: its words, the voice, the speed and the exact engine and model."""
    return hashlib.sha256(json.dumps([text, voice, speed, ENGINE, model_sha()]).encode("utf-8")).hexdigest()


def run_voice(job):
    """Start the runner in the voice environment on a job file; returns what it printed (its log)."""
    if not VOICE_PYTHON.is_file():
        raise Refused("the voice environment is not at %s (set PE_YT_AETHER_HOME)" % VOICE_PYTHON)
    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    run = subprocess.run([str(VOICE_PYTHON), "-I", str(HERE / "voice.py"), "batch", str(job)], capture_output=True, text=True,
                         encoding="utf-8", errors="replace", env=env)
    if run.returncode:
        raise Refused("the voice failed (exit %d): %s" % (run.returncode, (run.stderr or run.stdout).strip()[-400:]))
    return run.stdout


def speak(lines, out, voice=VOICE, speed=1.0, runner=None):
    """{id: wav path} for every (id, text) in `lines`, spoken offline; a text already cached under `out` is not spoken again."""
    out = Path(out)
    out.mkdir(parents=True, exist_ok=True)
    paths, todo, queued = {}, [], set()
    for ident, text in lines:
        path = out / (voice_key(text, voice, speed) + ".wav")
        paths[ident] = path
        if not path.is_file() and path not in queued:
            queued.add(path)
            todo.append({"text": text, "voice": voice, "speed": speed, "out": str(path)})
    if todo:
        job = out / "job.json"
        job.write_text(json.dumps(todo, indent=1), encoding="ascii")
        log = (runner or run_voice)(job)
        with open(out / "voice.log", "a", encoding="ascii", errors="replace") as f:
            f.write("# %s  %d line(s)  voice %s  speed %s\n%s\n" % (datetime.now().strftime("%Y-%m-%d %H:%M:%S"), len(todo), voice, speed, log.rstrip()))
        missing = [p.name for p in queued if not p.is_file()]
        if missing:
            raise Refused("the voice wrote no file for %d line(s): %s" % (len(missing), ", ".join(missing[:3])))
    return paths


def phonemes(texts):
    """{text: the phonemes Kokoro will say}, from the voice environment (a listen-free check of how a text will sound)."""
    if not VOICE_PYTHON.is_file():
        raise Refused("the voice environment is not at %s (set PE_YT_AETHER_HOME)" % VOICE_PYTHON)
    import tempfile
    with tempfile.TemporaryDirectory() as d:
        job = Path(d) / "texts.json"
        job.write_text(json.dumps(list(texts)), encoding="ascii")
        run = subprocess.run([str(VOICE_PYTHON), "-I", str(HERE / "voice.py"), "phonemes", str(job)], capture_output=True, text=True,
                             encoding="utf-8", errors="replace")
    if run.returncode:
        raise Refused("the phoneme check failed: %s" % run.stderr.strip()[-300:])
    return json.loads(run.stdout.strip().splitlines()[-1])


def main(argv):
    if len(argv) == 3 and argv[1] == "batch":
        batch(argv[2])
        return 0
    if len(argv) == 3 and argv[1] == "phonemes":
        phonemes_batch(argv[2])
        return 0
    if len(argv) == 2 and argv[1] == "offline":
        return offline()
    print(__doc__)
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
