"""Generates all boss announcements as WAV files with ElevenLabs (once, not at runtime).

Usage (standard library only):
  python tools/voice/generate.py --dry-run                 # list sentences and character count, no API calls
  python tools/voice/generate.py --voice "name or id"      # generate missing files
  Options: --force (regenerate all), --no-radio (no radio filter)

API key: environment variable ELEVENLABS_API_KEY (on Windows also read from HKCU\\Environment).
Output: src/BdoBossTimerz/Voice/<slug>.wav (PCM 16 kHz mono). File name and sentence must match
ReminderPlanner.SpokenText and VoiceClips.Slug exactly.
"""
import argparse, json, math, os, re, struct, sys, urllib.error, urllib.parse, urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCHEDULE = ROOT / "src" / "BdoBossTimerz" / "Data" / "schedule.json"
OUT = ROOT / "src" / "BdoBossTimerz" / "Voice"
RATE = 16000
MINUTES = [15, 10, 5, 0]  # 0 = "spawning now"
EXTRA = ["Timer activated", "Timer complete"]  # custom timer, same texts as in TrayApp
API = "https://api.elevenlabs.io/v1"
MODEL = "eleven_v3"
PREFIX = "[strong Russian accent] "  # direction tag for eleven_v3, not spoken


def slug(s: str) -> str:
    return re.sub(r"[^a-z0-9]+", "_", s.lower()).strip("_")


def spoken(names: list[str], minutes: int) -> str:
    n = names[0] if len(names) == 1 else ", ".join(names[:-1]) + " and " + names[-1]
    if minutes == 0:
        return f"{n} spawning now"
    return f"{n} spawning in {minutes} {'minute' if minutes == 1 else 'minutes'}"


def sentences() -> list[str]:
    d = json.loads(SCHEDULE.read_text(encoding="utf-8"))
    name = {b["id"]: b["name"] for b in d["bosses"]}
    combos = {tuple(name[i] for i in s["bosses"]) for s in d["slots"]}
    combos |= {tuple(name[i] for i in e["bosses"]) for e in d.get("events", [])}
    return sorted({spoken(list(c), m) for c in combos for m in MINUTES} | set(EXTRA))


def api_key() -> str:
    k = os.environ.get("ELEVENLABS_API_KEY")
    if not k and sys.platform == "win32":
        import winreg
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as h:
                k = winreg.QueryValueEx(h, "ELEVENLABS_API_KEY")[0]
        except OSError:
            pass
    if not k:
        sys.exit("ELEVENLABS_API_KEY is not set.")
    return k


def request(key: str, url: str, body: dict | None = None) -> bytes:
    req = urllib.request.Request(url, data=None if body is None else json.dumps(body).encode(),
                                 headers={"xi-api-key": key, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            return r.read()
    except urllib.error.HTTPError as e:
        sys.exit(f"API error {e.code}: {e.read().decode(errors='replace')[:300]}")


def voice_id(key: str, voice: str) -> str:
    voices = json.loads(request(key, f"{API}/voices"))["voices"]
    for v in voices:
        if voice in (v["voice_id"], v["name"]) or v["name"].lower().startswith(voice.lower()):
            return v["voice_id"]
    sys.exit("Voice not found. Available: " + ", ".join(v["name"] for v in voices))


def biquad(x: list[float], kind: str, f0: float, q: float = 0.707) -> list[float]:
    w = 2 * math.pi * f0 / RATE
    a = math.sin(w) / (2 * q)
    c = math.cos(w)
    if kind == "hp":
        b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
    else:
        b0, b1, b2 = (1 - c) / 2, 1 - c, (1 - c) / 2
    a0, a1, a2 = 1 + a, -2 * c, 1 - a
    y, x1, x2, y1, y2 = [], 0.0, 0.0, 0.0, 0.0
    for v in x:
        o = (b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1, y2, y1 = x1, v, y1, o
        y.append(o)
    return y


def trim(x: list[float], thr: float = 0.02, keep: int = RATE // 50) -> list[float]:
    """Trim leading/trailing silence (down to 20 ms) and shorten long pauses to 120 ms."""
    loud = [i for i, v in enumerate(x) if abs(v) > thr]
    if not loud:
        return x
    x = x[max(0, loud[0] - keep): loud[-1] + keep]
    out, quiet, maxq = [], 0, RATE * 12 // 100
    win = RATE // 100  # 10 ms blocks
    for i in range(0, len(x), win):
        blk = x[i:i + win]
        if max(abs(v) for v in blk) < thr:
            quiet += len(blk)
            if quiet > maxq:
                continue
        else:
            quiet = 0
        out.extend(blk)
    return out


def tempo(x: list[float], factor: float) -> list[float]:
    """Speed up without raising the pitch (WSOLA, 25 ms frames)."""
    if abs(factor - 1) < 0.01:
        return x
    n, hop, tol = RATE // 40, RATE // 80, RATE // 200
    win = [0.5 - 0.5 * math.cos(2 * math.pi * i / n) for i in range(n)]
    out = [0.0] * (int(len(x) / factor) + 2 * n)
    norm = [0.0] * len(out)
    prev = 0
    k = 0
    while True:
        target = int(k * hop * factor)
        if target + n + tol >= len(x):
            break
        best, bestv = target, -1e18
        if k:
            ref = prev + hop  # natural continuation of the previous frame
            for d in range(-tol, tol + 1, 2):
                c = target + d
                if c < 0 or c + n > len(x) or ref + n > len(x):
                    continue
                v = sum(x[ref + i] * x[c + i] for i in range(0, n, 4))
                if v > bestv:
                    best, bestv = c, v
        o = k * hop
        for i in range(n):
            out[o + i] += x[best + i] * win[i]
            norm[o + i] += win[i]
        prev = best
        k += 1
    m = k * hop + n
    return [out[i] / norm[i] if norm[i] > 1e-3 else 0.0 for i in range(min(m, len(out)))]


def process(pcm: bytes, radio: bool = True, speed: float = 1.15) -> bytes:
    """Trim silence, speed up, then a light radio sound (band-pass, little saturation, no noise)."""
    x = [s / 32768 for s in struct.unpack(f"<{len(pcm) // 2}h", pcm)]
    x = tempo(trim(x), speed)
    if radio:
        x = biquad(biquad(biquad(x, "hp", 250), "hp", 250), "lp", 4500)
        x = [math.tanh(1.2 * v) / math.tanh(1.2) for v in x]
    peak = max(1e-6, max(abs(v) for v in x))
    return struct.pack(f"<{len(x)}h", *(int(max(-1, min(1, v / peak * 0.89)) * 32767) for v in x))


def wav(pcm: bytes) -> bytes:
    pad = b"\x00\x00" * (RATE // 10)  # 100 ms of silence at the start so nothing gets cut off
    data = pad + pcm
    return (b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVE"
            + b"fmt " + struct.pack("<IHHIIHH", 16, 1, 1, RATE, RATE * 2, 2, 16)
            + b"data" + struct.pack("<I", len(data)) + data)


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    p = argparse.ArgumentParser()
    p.add_argument("--voice")
    p.add_argument("--dry-run", action="store_true")
    p.add_argument("--force", action="store_true")
    p.add_argument("--no-radio", action="store_true")
    p.add_argument("--speed", type=float, default=1.15, help="speed factor (post-processing)")
    p.add_argument("--only", help="only sentences containing this text (for previews)")
    a = p.parse_args()

    todo = [s for s in sentences() if not a.only or a.only.lower() in s.lower()]
    if not a.force:
        todo = [s for s in todo if not (OUT / f"{slug(s)}.wav").exists()]
    print(f"{len(todo)} sentences, {sum(len(s) for s in todo)} characters")
    if a.dry_run or not todo:
        for s in todo[:10]:
            print("  " + s)
        return
    if not a.voice:
        sys.exit("--voice is required")
    key = api_key()
    vid = voice_id(key, a.voice)
    OUT.mkdir(parents=True, exist_ok=True)
    for i, s in enumerate(todo, 1):
        pcm = request(key, f"{API}/text-to-speech/{vid}?output_format=pcm_{RATE}",
                      {"text": PREFIX + s, "model_id": MODEL})
        (OUT / f"{slug(s)}.wav").write_bytes(wav(process(pcm, not a.no_radio, a.speed)))
        print(f"  {i}/{len(todo)} {s}")


if __name__ == "__main__":
    main()
