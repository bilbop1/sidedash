"""Optional ElevenLabs Scribe on Copy. No socket is opened while buffering."""
from concurrent.futures import ThreadPoolExecutor
import http.client
import json
import math
import os
from pathlib import Path
import re
import secrets
import sys


CONFIG = Path(__file__).resolve().with_name("elevenlabs.dpapi")
HOST = "api.elevenlabs.io"
RATE = 16_000


class Unavailable(Exception):
    """Fixed, safe-to-display reason. Never include provider responses or headers."""


def _request(key, path, body=None, boundary=None, allowed=lambda: True):
    # One HTTPS origin, no redirects, retries, HTTP debugging or proxy credentials.
    conn = http.client.HTTPSConnection(HOST, timeout=25)
    try:
        headers = {"xi-api-key": key}
        if body is not None:
            headers["Content-Type"] = "multipart/form-data; boundary=" + boundary
        conn.connect()
        if not allowed():
            raise InterruptedError()
        conn.request("POST" if body is not None else "GET", path, body, headers)
        response = conn.getresponse()
        if response.status != 200:
            raise Unavailable("Access or quota" if response.status in (401, 402, 403) else "Service unavailable")
        data = response.read(4_194_305)
        if len(data) > 4_194_304:
            raise Unavailable("Oversized response")
        return json.loads(data)
    finally:
        conn.close()


def check_plan(key, reserve=1):
    plan = _request(key, "/v1/user/subscription")
    if (plan.get("status") != "active" or plan.get("allowed_to_extend_character_limit") is not False
            or not 0 <= plan["character_count"] <= plan["character_limit"] - reserve):
        raise Unavailable("Check credits or overages")
    return plan["character_count"], plan["character_limit"]


def enable(key):
    import win32crypt
    key = key.strip()
    if not re.fullmatch(r"[A-Za-z0-9_-]{20,256}", key):
        raise Unavailable("Invalid key")
    check_plan(key)
    # Windows DPAPI, current user. No credential in settings, arguments or git.
    protected = win32crypt.CryptProtectData(key.encode("ascii"), "Desk Transcript", None, None, None, 1)
    tmp = CONFIG.with_suffix(".dpapi.tmp")
    tmp.write_bytes(protected)
    os.replace(tmp, CONFIG)


def read_key():
    import win32crypt
    return win32crypt.CryptUnprotectData(CONFIG.read_bytes(), None, None, None, 1)[1].decode("ascii")


def _upload(key, samples, allowed):
    # Separate mono requests keep simultaneous speakers and permit diarization
    # within each source. A multichannel batch would fix one label per channel.
    params = dict(model_id="scribe_v3", language_code="en", file_format="pcm_s16le_16",
                  timestamps_granularity="word", diarize="true", tag_audio_events="false")
    boundary = secrets.token_hex(24)
    prefix = "".join(f'--{boundary}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'
                     for k, v in params.items())
    prefix += (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="clip.pcm"\r\n'
               'Content-Type: application/octet-stream\r\n\r\n')
    body = b"".join((prefix.encode("ascii"), samples, f"\r\n--{boundary}--\r\n".encode("ascii")))
    return _request(key, "/v1/speech-to-text", body, boundary, allowed)


def _words(source, result, duration):
    rows = []
    for word in result["words"]:
        if word["type"] != "word":
            continue
        text = " ".join(word["text"].split())
        start, end = float(word["start"]), float(word["end"])
        if (not math.isfinite(start) or not math.isfinite(end) or
                not 0 <= start <= end <= duration + 1 or not text or "\0" in text):
            raise Unavailable("Invalid transcript")
        speaker = re.fullmatch(r"speaker_(\d{1,3})", word.get("speaker_id") or "")
        label = source + (" " + str(int(speaker[1]) + 1) if speaker else " ?")
        rows.append((start, end, label, text))
    if not rows and result.get("text", "").strip():
        raise Unavailable("Missing timestamps")
    return rows


def format_turns(rows):
    lines = []
    last = None
    first = previous_end = 0
    for start, end, label, text in sorted(rows, key=lambda r: r[0]):
        if label != last or start - previous_end >= 1 or start - first >= 10:
            m, s = divmod(int(start), 60)
            lines.append(f"[{m:02d}:{s:02d}] {label}: {text}")
            first = start
        else:
            lines[-1] += ("" if text[0] in ".,!?;:%)]'" else " ") + text
        last, previous_end = label, end
    return "\n".join(lines)


def transcribe(tracks, allowed, key=None):
    mic, pc = tracks
    if (mic.size != pc.size or mic.size not in (RATE * 60 * n for n in (2, 3, 4, 5))
            or any(a.ndim != 1 or a.dtype.str != "<i2" or not a.flags.c_contiguous for a in tracks)):
        raise ValueError("Invalid selection")
    active = [(label, a) for label, a in zip(("Mic", "PC"), tracks) if a.any()]
    if not active:
        return ""
    if not allowed():
        raise InterruptedError()
    key = key if key is not None else read_key()
    # Conservative preflight for two concurrent jobs. The provider-side
    # overage switch, checked above, is the actual spending limit.
    check_plan(key, reserve=30 * len(active) * (mic.size // (60 * RATE)))
    rows = []
    with ThreadPoolExecutor(max_workers=2) as pool:
        jobs = [(label, pool.submit(_upload, key, a, allowed)) for label, a in active]
        for label, job in jobs:
            rows.extend(_words(label, job.result(), mic.size / RATE))
    if not allowed():
        raise InterruptedError()
    return format_turns(rows)


def main(args):
    if args == ["disable"]:
        CONFIG.unlink(missing_ok=True)
    elif args == ["enable"]:
        import getpass
        if not sys.stdin.isatty():
            return 2
        print("Each Copy sends the selected mic and playback audio to ElevenLabs. Credits and retention apply.")
        if input("Do all participants consent? Type YES to enable: ") != "YES":
            return 2
        try:
            enable(getpass.getpass("ElevenLabs key (hidden): "))
        except Exception:
            print("Setup failed. Check User Read, remaining credits and disabled overages.")
            return 3
    elif args != ["status"]:
        print("Usage: desk_scribe.py enable | disable | status")
        return 2
    print("ElevenLabs on Copy configured" if CONFIG.is_file() else "Local only")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
