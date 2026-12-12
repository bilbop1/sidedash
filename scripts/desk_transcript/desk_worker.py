"""Local audio history. Only a Copy child can use opt-in cloud recognition."""
import ctypes
import json
import os
from pathlib import Path
import secrets
import subprocess
import sys
import threading
import time

for var in ("OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS", "MKL_NUM_THREADS"):
    os.environ[var] = "1"
os.environ["HF_HUB_OFFLINE"] = "1"
HOME = Path(__file__).resolve().parent
WINDOWS = (2, 3, 4, 5)
ACTIVE = ("buffering", "ready", "copying")
# This flag is written only by an explicit Start, never by install or a copy request.
ENABLED = HOME / "enabled"


def read_json(file):
    if file.stat().st_size > 8192:
        raise ValueError("Invalid state")
    return json.loads(file.read_text(encoding="utf-8-sig"))


def write_json(file, data):
    tmp = file.with_suffix(".tmp")
    tmp.write_text(json.dumps(data), encoding="utf8")
    for delay in (0.015, 0.04, 0.1, 0):
        try:
            os.replace(tmp, file)
            return
        except PermissionError:
            if not delay:
                raise
            time.sleep(delay)


def safe():
    """No per-process polling. Buffer only on the unlocked interactive desktop."""
    try:
        user = ctypes.windll.user32
        user.OpenInputDesktop.restype = ctypes.c_void_p
        desktop = user.OpenInputDesktop(0, False, 1)
        if not desktop:
            return False
        try:
            name = ctypes.create_unicode_buffer(256)
            needed = ctypes.c_ulong()
            return bool(user.GetUserObjectInformationW(ctypes.c_void_p(desktop), 2, name,
                    ctypes.sizeof(name), ctypes.byref(needed))) and name.value.lower() == "default"
        finally:
            user.CloseDesktop(ctypes.c_void_p(desktop))
    except Exception:
        return False


def request(folder, op, minutes=2):
    if op not in ("copy", "stop") or type(minutes) is not int or minutes not in WINDOWS:
        return False
    try:
        if op == "stop":
            (folder / "enabled").unlink(missing_ok=True)
        status = read_json(folder / "status.json")
        if not -1 <= time.time() - status["updated"] <= 8 or status["state"] not in ACTIVE + ("paused","error"):
            return False
        if op == "copy" and (status["state"] != "ready" or status["seconds"] < minutes * 60):
            return False
        write_json(folder / (op + ".json"), dict(session=status["session"], minutes=minutes, at=time.time()))
        return True
    except (OSError, ValueError, KeyError, TypeError):
        return False


def take(folder, session, op):
    signal = folder / (op + ".json")
    if not signal.exists():
        return None
    try:
        item = read_json(signal)
        signal.unlink(missing_ok=True)
        if item["session"] != session:
            return None
        if op == "stop":
            return True
        if (-1 <= time.time() - item["at"] < 5 and type(item["minutes"]) is int
                and item["minutes"] in WINDOWS):
            return item["minutes"]
    except (ValueError, OSError, TypeError, KeyError):
        return None


def copy_text(text, allowed):
    """Offer CF_UNICODETEXT to Win+V history and explicitly exclude cloud clipboard."""
    import win32clipboard as cb
    if not text.strip() or "\0" in text:
        return False
    for delay in (0.02, 0.06, 0.16, 0.32):
        try:
            cb.OpenClipboard()
        except Exception:
            time.sleep(delay)
            continue
        try:
            if not allowed():
                return False
            cloud = cb.RegisterClipboardFormat("CanUploadToCloudClipboard")
            history = cb.RegisterClipboardFormat("CanIncludeInClipboardHistory")
            cb.EmptyClipboard()
            cb.SetClipboardData(cloud, bytes(4))
            cb.SetClipboardData(history, (1).to_bytes(4, "little"))
            cb.SetClipboardText(text, cb.CF_UNICODETEXT)
            return cb.GetClipboardData(cb.CF_UNICODETEXT) == text
        finally:
            cb.CloseClipboard()
    return False


class Speech:
    """One idle-priority helper, fed raw PCM over anonymous pipes, never a file."""
    def __init__(self, tracks):
        self.text = None
        self.local_fallback = False
        self.started = time.monotonic()
        self.proc = subprocess.Popen(
            [sys.executable, "-B", "-E", str(HOME / "desk_worker.py"), "recognize-status"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            creationflags=subprocess.CREATE_NO_WINDOW | subprocess.IDLE_PRIORITY_CLASS)
        def send():
            try:
                data, _ = self.proc.communicate(b"".join(a.tobytes() for a in tracks), timeout=300)
                if self.proc.returncode in (0, 10):
                    self.text = data.decode("utf8")
                    self.local_fallback = self.proc.returncode == 10
            except (OSError, ValueError, subprocess.TimeoutExpired):
                self.proc.kill()
                self.proc.wait()
            finally:
                for a in tracks:
                    a.fill(0)
        self.thread = threading.Thread(target=send, daemon=True)
        self.thread.start()

    def close(self):
        if self.proc.poll() is None:
            self.proc.kill()
        self.thread.join(timeout=2)


def recognize_tracks(tracks, folder, unlocked, local, cloud):
    config = folder / "elevenlabs.dpapi"
    if not config.is_file():
        return local(tracks, lambda: False), False

    def allowed():
        return (unlocked() and (folder / "enabled").exists()
                and not (folder / "stop.json").exists() and config.is_file())
    if not allowed():
        raise InterruptedError()
    try:
        return cloud(tracks, allowed), False
    except InterruptedError:
        raise
    except Exception:
        # No cloud retries, partial transcript or credential rotation. Reuse
        # the exact snapshot locally even if only one source failed.
        if not allowed():
            raise InterruptedError() from None
        return local(tracks, lambda: not allowed()), True


def recognize(report_fallback=False):
    import numpy as np
    from desk_audio import transcribe, RATE
    import desk_scribe
    raw = sys.stdin.buffer.read(RATE * 60 * max(WINDOWS) * 4 + 1)
    if len(raw) not in [RATE * 60 * m * 4 for m in WINDOWS]:
        return 2
    tracks = np.frombuffer(raw, dtype="<i2").reshape(2, -1)
    text, fallback = recognize_tracks(tracks, HOME, safe, transcribe, desk_scribe.transcribe)
    sys.stdout.buffer.write(text.encode("utf8"))
    # Already-running older parents only accept zero, even on local fallback.
    return 10 if fallback and report_fallback else 0


def serve(ring_factory, folder=HOME, allowed=safe, speech=Speech, copy=copy_text, enabled=lambda: True):
    session = secrets.token_hex(16)
    ring = job = None
    state, notice = "error", "Unable to start audio"
    def report(kind, msg, seconds=0):
        write_json(folder / "status.json", dict(session=session, updated=time.time(),
                   state=kind, seconds=seconds, notice=msg))
    def stopped():
        return not enabled() or take(folder, session, "stop")
    try:
        if not allowed():
            state, notice = "paused", "Desktop locked"
            return 3
        report("buffering", "Opening mic + PC")
        ring = ring_factory()
        if not allowed() or stopped():
            state, notice = "off", "Start cancelled"
            return 3
        ring.start()
        seen = last = 0
        until = 0
        msg = ""
        while True:
            now = time.monotonic()
            if stopped():
                state, notice = "off", "Stopped and cleared"
                return 0
            if (seen and now - seen > 5) or not allowed():
                state, notice = "paused", "Session paused"
                return 3
            seen = now
            ring.check()
            seconds = ring.seconds()
            minutes = take(folder, session, "copy")
            if job is not None and not job.thread.is_alive():
                job.close()
                if job.text is None:
                    msg = "Transcription failed"
                elif not job.text.strip():
                    msg = "No speech detected"
                else:
                    # Never overwrite a newer clipboard selection or publish on stop.
                    def can_commit():
                        return (enabled() and not (folder / "stop.json").exists() and allowed()
                                and ctypes.windll.user32.GetClipboardSequenceNumber() == original)
                    success = "Copied locally (cloud unavailable)" if getattr(job, "local_fallback", False) else "Copied to clipboard"
                    msg = success if copy(job.text, can_commit) else "Copy skipped or busy"
                until, job, last = now + 10, None, 0
            elif minutes and job is None and seconds >= minutes * 60:
                original = ctypes.windll.user32.GetClipboardSequenceNumber()
                job = speech(ring.snapshot(minutes))
                last, until = 0, 0
            if now - last >= 1:
                kind = "copying" if job else "ready" if seconds >= 120 else "buffering"
                mode = "ElevenLabs on Copy" if (folder / "elevenlabs.dpapi").is_file() else ""
                report(kind, msg if now < until else mode, seconds)
                last = now
            time.sleep(0.1 if job else 0.4)
    except FileNotFoundError:
        notice = "Local model unavailable"
        return 4
    except Exception:
        notice = "Audio interrupted"
        return 5
    finally:
        if job:
            job.close()
        try:
            if ring:
                ring.close()
        finally:
            report(state, notice)


def start(resume=False):
    from ctypes import wintypes
    kernel = ctypes.windll.kernel32
    kernel.CreateMutexW.restype = wintypes.HANDLE
    handle = kernel.CreateMutexW(None, False, r"Local\DeskTranscript.Capture")
    if not handle or kernel.GetLastError() == 183:
        return 6
    # All ASR helpers die with the worker even on an unclean exit.
    import win32job, win32api
    group = win32job.CreateJobObject(None, "DeskTranscript." + secrets.token_hex(16))
    kind = win32job.JobObjectExtendedLimitInformation
    limits = win32job.QueryInformationJobObject(group, kind)
    limits["BasicLimitInformation"]["LimitFlags"] |= win32job.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    win32job.SetInformationJobObject(group, kind, limits)
    win32job.AssignProcessToJobObject(group, win32api.GetCurrentProcess())
    def factory():
        from desk_audio import AudioRing, find_model
        find_model()
        return AudioRing()
    if not resume:
        ENABLED.touch()
    delay = 15
    result = 0
    while ENABLED.exists():
        begin = time.monotonic()
        result = serve(factory, enabled=ENABLED.exists)
        if result == 0 or not ENABLED.exists():
            break
        retry = 2 if result == 3 else delay
        if result != 3:
            delay = 15 if time.monotonic() - begin >= 60 else min(300, delay * 2)
        # Keep status and Stop responsive during device loss. Never store audio on disk.
        for _ in range(retry):
            if not ENABLED.exists():
                break
            if result != 3 or not safe():
                time.sleep(1)
                data = read_json(HOME / "status.json")
                data["updated"] = time.time()
                write_json(HOME / "status.json", data)
            else:
                break
    write_json(HOME / "status.json", dict(session="", updated=time.time(), state="off",
                                          seconds=0, notice="Stopped and cleared"))
    # This process belongs to its own kill-on-close job. Exit with an explicit status.
    os._exit(result)


def main(args):
    if args in (["recognize"], ["recognize-status"]):
        return recognize(args == ["recognize-status"])
    if args == ["start"] or args == ["resume"]:
        return start(args == ["resume"])
    if args == ["stop"]:
        return 0 if request(HOME, "stop") else 2
    if len(args) == 2 and args[0] == "copy" and args[1] in ("2", "3", "4", "5"):
        return 0 if request(HOME, "copy", int(args[1])) else 2
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
