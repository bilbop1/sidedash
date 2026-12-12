"""WASAPI capture for Desk Transcript. Audio stays in memory for up to five minutes."""
from collections import deque
from contextlib import suppress
import os
from pathlib import Path
import threading
import time

import numpy as np


RATE = 16_000
HISTORY = 300 * RATE
SOURCE_NAMES = ("Mic", "PC")


def find_model():
    """Require cached weights AND local tokenizer to avoid the tokenizer's network fallback."""
    override = os.getenv("DESK_TRANSCRIPT_MODEL")
    if override:
        options = [Path(override).expanduser()]
    else:
        home = Path(os.getenv("HF_HOME", Path.home() / ".cache" / "huggingface"))
        cache = Path(os.getenv("HF_HUB_CACHE", home / "hub"))
        options = []
        fast = Path(__file__).with_name("fast-local").is_file()
        preferred = ("base.en", "small.en") if fast else ("small.en", "base.en")
        for name in (*preferred, "small", "base", "tiny.en"):
            snapshots = cache / ("models--Systran--faster-whisper-" + name) / "snapshots"
            options.extend(sorted(snapshots.glob("*")))
    for folder in options:
        try:
            if all((folder / f).is_file() and (folder / f).stat().st_size > 0
                   for f in ("model.bin", "config.json", "tokenizer.json")):
                return folder.resolve()
        except OSError:
            continue
    raise FileNotFoundError("No offline speech model. Set DESK_TRANSCRIPT_MODEL to its directory.")


class _Track:
    """Timestamped mono blocks. WASAPI loopback can stop delivering packets in silence."""

    def __init__(self, av, device):
        self.rate = int(device["defaultSampleRate"])
        self.channels = int(device["maxInputChannels"])
        if not 8_000 <= self.rate <= 384_000 or not 1 <= self.channels <= 32:
            raise RuntimeError("Unsupported WASAPI input format")
        self.av = av
        self.silence = bytes((self.rate // 20) * self.channels * 2)
        self.resampler = None
        self.blocks = deque()
        self.end = 0

    def append(self, raw, count, now):
        if not 0 < count <= self.rate or len(raw) != count * self.channels * 2:
            raise RuntimeError("Invalid packet size")
        # Reset the converter across real silences. Propagate small scheduling jitter
        # through the sample clock rather than punching holes in the waveform.
        step = round(count * RATE / self.rate)
        gap = now - step - self.end
        if gap < -RATE // 4 or len(self.blocks) >= 12_000:
            raise RuntimeError("Invalid audio clock")
        if abs(gap) > RATE // 8:
            self.resampler = None
            self.end = max(self.end, now - step, 0)
        if raw == self.silence:
            # No resampling or allocation during digital silence. window() fills holes.
            if self.resampler is not None:
                # Preserve the last filter samples and the source clock at speech end.
                self._store(self.resampler.resample(None))
            self.resampler = None
            self.end += step
            return
        if self.resampler is None:
            self.resampler = self.av.AudioResampler(format="s16", layout="mono", rate=RATE)
        if self.channels <= 2:
            # Native simultaneous stereo downmix and resampling avoids two conversions
            # and a Python-side mean on both of the usual 48 kHz inputs.
            layout = "mono" if self.channels == 1 else "stereo"
            frame = self.av.AudioFrame(format="s16", layout=layout, samples=count)
            frame.planes[0].update(raw)
        else:
            source = np.frombuffer(raw, dtype="<i2").reshape(count, self.channels)
            mono = source.mean(axis=1, dtype=np.float32).astype(np.int16)
            frame = self.av.AudioFrame.from_ndarray(mono[None, :], format="s16", layout="mono")
        frame.sample_rate = self.rate
        self._store(self.resampler.resample(frame))

    def _store(self, parts):
        for part in parts:
            samples = np.frombuffer(part.planes[0], dtype="<i2", count=part.samples).copy()
            self.blocks.append((self.end, samples))
            self.end += samples.size

    def expire(self, cutoff):
        if self.end <= cutoff:
            self.resampler = None
        while self.blocks:
            start, data = self.blocks[0]
            if start >= cutoff:
                break
            removed = min(cutoff - start, data.size)
            data[:removed] = 0
            if removed < data.size:
                self.blocks[0] = (start + removed, data[removed:])
                break
            self.blocks.popleft()

    def window(self, start, end):
        pcm = np.zeros(end - start, dtype=np.int16)
        for ts, data in self.blocks:
            lo, hi = max(ts, start), min(end, ts + data.size)
            if lo < hi:
                pcm[lo - start:hi - start] = data[lo - ts:hi - ts]
        return pcm

    def clear(self):
        for _, data in self.blocks:
            data.fill(0)
        self.blocks.clear()
        self.resampler = None
        self.end = 0


class AudioRing:
    """The caller controls startup, stopping and recovery from device loss."""

    def __init__(self):
        self._life = threading.RLock()
        self._lock = threading.Lock()
        self._streams = []
        self._tracks = []
        self._audio = None
        self._error = None
        self._epoch = None

    def _now(self):
        return max(0, round((time.monotonic() - self._epoch) * RATE))

    def _callback(self, pa, index):
        def consume(raw, count, _time_info, status):
            with self._lock:
                if self._epoch is None or self._error:
                    return None, pa.paAbort
                try:
                    now = self._now()
                    track = self._tracks[index]
                    if status or (index == 0 and now - track.end > 2 * RATE):
                        raise RuntimeError("Discontinuous capture")
                    track.append(raw, count, now)
                    for channel in self._tracks:
                        channel.expire(max(now, channel.end) - HISTORY)
                    return None, pa.paContinue
                except Exception:
                    # PortAudio would print the traceback of a raising callback.
                    self._error = SOURCE_NAMES[index] + " audio capture interrupted"
                    return None, pa.paAbort
        return consume

    def start(self):
        import av
        import pyaudiowpatch as pa

        with self._life:
            if self._audio is not None:
                raise RuntimeError("Audio already started")
            try:
                self._audio = pa.PyAudio()
                mic = self._audio.get_default_wasapi_device(d_in=True)
                pc = self._audio.get_default_wasapi_loopback()
                if mic["isLoopbackDevice"] or not pc["isLoopbackDevice"]:
                    raise RuntimeError("Expected microphone and output loopback")
                for index, device in enumerate((mic, pc)):
                    track = _Track(av, device)
                    self._tracks.append(track)
                    self._streams.append(self._audio.open(
                        format=pa.paInt16, rate=track.rate, channels=track.channels,
                        frames_per_buffer=track.rate // 20, input=True, start=False,
                        input_device_index=device["index"], stream_callback=self._callback(pa, index)))
                with self._lock:
                    self._error = None
                    self._epoch = time.monotonic()
                for stream in self._streams:
                    stream.start_stream()
                self.check()
            except BaseException:
                self.close()
                raise

    def check(self):
        with self._life:
            with self._lock:
                if self._epoch is None:
                    raise RuntimeError("Audio is off")
                if self._error:
                    raise RuntimeError(self._error)
                if self._now() - self._tracks[0].end > 2 * RATE:
                    raise RuntimeError("Microphone is no longer delivering audio")
            if not all(stream.is_active() for stream in self._streams):
                raise RuntimeError("Audio device disconnected")

    def seconds(self):
        with self._lock:
            if self._epoch is None or self._error:
                return 0
            return min(self._now(), self._tracks[0].end, HISTORY) // RATE

    def snapshot(self, minutes):
        """Independent, picklable (mic, loopback) 16 kHz int16 arrays ending now."""
        if type(minutes) is not int or minutes not in (2, 3, 4, 5):
            raise ValueError("Choose 2, 3, 4 or 5 minutes")
        length = minutes * 60 * RATE
        with self._life:
            self.check()
            with self._lock:
                end = self._now()
                if self._error:
                    raise RuntimeError(self._error)
                if min(end, self._tracks[0].end) < length:
                    raise ValueError("Requested audio is still buffering")
                return tuple(t.window(end - length, end) for t in self._tracks)

    def close(self):
        with self._life:
            with self._lock:
                self._epoch = None
                for track in self._tracks:
                    track.clear()
                self._tracks.clear()
            # Never wait for the native callback while holding its lock.
            for stream in self._streams:
                with suppress(OSError, ValueError):
                    stream.close()
            self._streams.clear()
            if self._audio is not None:
                audio, self._audio = self._audio, None
                audio.terminate()


def _level(samples):
    """Estimate speech level from active 100 ms windows, independently per source."""
    pcm = samples.astype(np.float32) / 32768
    width = RATE // 10
    blocks = pcm[:pcm.size // width * width].reshape(-1, width)
    rms = np.sqrt(np.mean(blocks ** 2, axis=1))
    active = rms[rms > 0.0005]
    if not active.size:
        return None
    gain = min(40.0, 0.08 / float(np.percentile(active, 90)))
    return np.clip(pcm * gain, -1, 1)


def transcribe(snapshot, cancelled):
    """Run in a dedicated child. Keep the two sources separate through recognition."""
    def guard():
        if cancelled():
            raise InterruptedError("Transcription cancelled")

    guard()
    os.environ.update(HF_HUB_OFFLINE="1", TOKENIZERS_PARALLELISM="false")
    model = None
    rows = []
    for source, samples in zip(SOURCE_NAMES, snapshot, strict=True):
        guard()
        pcm = _level(samples)
        if pcm is None:
            continue
        if model is None:
            path = find_model()
            from faster_whisper import WhisperModel
            guard()
            model = WhisperModel(str(path), device="cpu", compute_type="int8", cpu_threads=1,
                                 num_workers=1, local_files_only=True)
        guard()
        segments, _ = model.transcribe(
            pcm, language="en", temperature=0.0, beam_size=1,
            vad_filter=True, vad_parameters=dict(min_silence_duration_ms=400),
            condition_on_previous_text=False, word_timestamps=True)
        for segment in segments:
            guard()
            # A segment may span a reply on the other channel. Split on pauses
            # only if the recognizer aligned the entire segment without loss.
            words = getattr(segment, "words", None)
            if words and "".join(w.word for w in words).strip() == segment.text.strip():
                first = 0
                for i in range(1, len(words) + 1):
                    if i == len(words) or words[i].start - words[i - 1].end >= 1.0:
                        text = "".join(w.word for w in words[first:i]).strip()
                        if text:
                            rows.append((float(words[first].start), source, text))
                        first = i
                continue
            text = segment.text.strip()
            if text:
                rows.append((float(segment.start), source, text))
    guard()
    lines = []
    for start, source, text in sorted(rows, key=lambda row: row[0]):
        m, s = divmod(max(0, int(start)), 60)
        lines.append(f"[{m:02d}:{s:02d}] {source}: {text}")
    return "\n".join(lines)
