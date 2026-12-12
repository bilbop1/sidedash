"""In-memory synthetic signals only. No microphone, desktop capture, model or network."""
import os
from pathlib import Path
import pickle
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

import av
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts" / "desk_transcript"))
import desk_audio as audio


def packet(n, left, right=None):
    values = [left] if right is None else [left, right]
    return np.broadcast_to(np.array(values, dtype=np.int16), (n, len(values))).tobytes()


class CaptureTests(unittest.TestCase):
    def setUp(self):
        self.now = 0
        self.callbacks = []
        self.devices = Mock()
        self.devices.get_default_wasapi_device.return_value = dict(
            defaultSampleRate=16000, maxInputChannels=1, isLoopbackDevice=False, index=9)
        self.devices.get_default_wasapi_loopback.return_value = dict(
            defaultSampleRate=16000, maxInputChannels=2, isLoopbackDevice=True, index=7)

        def open_stream(**opts):
            self.callbacks.append(opts["stream_callback"])
            stream = Mock()
            stream.is_active.return_value = True
            return stream

        self.devices.open.side_effect = open_stream
        fake = SimpleNamespace(PyAudio=lambda: self.devices, paInt16=8, paAbort=2, paContinue=0)
        self.enterContext(patch.dict(sys.modules, pyaudiowpatch=fake))
        self.enterContext(patch.object(audio.time, "monotonic", lambda: self.now))
        self.ring = audio.AudioRing()
        self.addCleanup(self.ring.close)

    def test_both_sources_gaps_selection_expiry_and_purge(self):
        self.assertEqual(self.ring.seconds(), 0)
        self.devices.open.assert_not_called()
        self.ring.start()
        self.assertEqual([x.kwargs["input_device_index"] for x in self.devices.open.call_args_list], [9, 7])
        with self.assertRaises(ValueError):
            self.ring.snapshot(2)
        for bad in (1, 6, "2", True, 2.0):
            with self.assertRaises(ValueError):
                self.ring.snapshot(bad)
        for self.now in range(1, 303):
            self.assertEqual(self.callbacks[0](packet(16000, self.now), 16000, {}, 0)[1], 0)
            if self.now in (1, 222, 272):
                self.assertEqual(self.callbacks[1](packet(16000, 4000, 8000), 16000, {}, 0)[1], 0)
        self.assertEqual(self.ring.seconds(), 300)
        self.assertEqual(self.ring._tracks[0].blocks[0][0], 2 * audio.RATE)
        self.assertEqual(len(self.ring._tracks[1].blocks), 2)
        for minutes in range(2, 6):
            mic, pc = self.ring.snapshot(minutes)
            self.assertEqual((mic.size, pc.size), (minutes * 60 * audio.RATE,) * 2)
            self.assertEqual(mic.dtype, np.int16)
            self.assertEqual((mic[0], mic[-1]), (303 - minutes * 60, 302))
            self.assertEqual(pc[-31 * audio.RATE], 6000)
            self.assertEqual(pc[-81 * audio.RATE], 6000)
            self.assertEqual(np.count_nonzero(pc), 2 * audio.RATE)
        retained = self.ring._tracks[0].blocks[-1][1]
        streams = list(self.ring._streams)
        self.ring.close()
        self.ring.close()
        self.devices.terminate.assert_called_once()
        for s in streams:
            s.close.assert_called_once()
        self.assertFalse(retained.any())
        self.assertEqual(self.ring.seconds(), 0)
        self.assertEqual(self.callbacks[0](None, 0, {}, 0)[1], 2)
        self.assertEqual(pickle.loads(pickle.dumps(mic[:12]))[0], 3)

    def test_silent_loopback_is_allowed_but_stopped_mic_is_not(self):
        self.ring.start()
        self.now = 1
        self.callbacks[0](packet(audio.RATE, 0), audio.RATE, {}, 0)
        self.ring.check()
        self.now = 4
        with self.assertRaisesRegex(RuntimeError, "Microphone"):
            self.ring.check()

    def test_digital_silence_advances_without_retaining_packets(self):
        self.ring.start()
        for tick in range(1, 41):
            self.now = tick / 20
            for index, channels in enumerate((1, 2)):
                self.assertEqual(self.callbacks[index](bytes(800 * 2 * channels), 800, {}, 0)[1], 0)
        self.ring.check()
        self.assertEqual(self.ring.seconds(), 2)
        for track in self.ring._tracks:
            self.assertFalse(track.blocks)
            self.assertIsNone(track.resampler)

    def test_stereo_to_silence_preserves_clock_and_packet_gap(self):
        track = audio._Track(av, dict(defaultSampleRate=48000, maxInputChannels=2))
        for tick in range(1, 41):
            raw = packet(2400, 2000, 4000) if tick % 2 else bytes(9600)
            track.append(raw, 2400, tick * 800)
        self.assertEqual(track.end, 2 * audio.RATE)
        track.append(packet(2400, 4000, 6000), 2400, 6 * audio.RATE)
        self.assertFalse(track.window(2 * audio.RATE, 5 * audio.RATE).any())
        self.assertLess(abs(int(track.window(6 * audio.RATE - 400, 6 * audio.RATE)[0]) - 5000), 3)
        track.expire(7 * audio.RATE)
        self.assertFalse(track.blocks)
        self.assertIsNone(track.resampler)

    def test_cap_accounts_for_callback_jitter(self):
        self.ring.start()
        with patch.object(audio, "HISTORY", audio.RATE):
            for n in range(1, 5):
                self.now = n - 0.08
                self.assertEqual(self.callbacks[0](packet(16000, n), 16000, {}, 0)[1], 0)
            self.assertLessEqual(sum(data.size for _, data in self.ring._tracks[0].blocks),
                                 audio.RATE)

    def test_overflow_faults_both_streams(self):
        self.ring.start()
        self.assertEqual(self.callbacks[1](b"", 0, {}, 2)[1], 2)
        self.assertEqual(self.callbacks[0](b"", 0, {}, 0)[1], 2)
        with self.assertRaisesRegex(RuntimeError, "PC audio"):
            self.ring.check()

    def test_device_loss(self):
        self.ring.start()
        self.ring._streams[1].is_active.return_value = False
        with self.assertRaisesRegex(RuntimeError, "disconnected"):
            self.ring.check()

    def test_open_failure_closes_partial_stream(self):
        stream = Mock()
        self.devices.open.side_effect = [stream, OSError("test failure")]
        with self.assertRaises(OSError):
            self.ring.start()
        stream.close.assert_called_once()
        self.devices.terminate.assert_called_once()
        self.assertEqual(self.ring.seconds(), 0)

    def test_real_resampler_and_partial_expiry(self):
        for rate in (44100, 48000, 96000):
            track = audio._Track(av, dict(defaultSampleRate=rate, maxInputChannels=2))
            for i in range(1, 5):
                track.append(packet(rate // 20, 2000, 3000), rate // 20, i * 800)
            self.assertLess(abs(track.end - 3200), 40)
            track.expire(123)
            self.assertEqual(track.window(0, 130)[122], 0)
            self.assertLess(abs(int(track.window(0, 130)[123]) - 2500), 3)


class RecognitionTests(unittest.TestCase):
    def setUp(self):
        self.enterContext(patch.dict(os.environ))
        self.model_type = Mock()
        self.enterContext(patch.dict(sys.modules, faster_whisper=SimpleNamespace(WhisperModel=self.model_type)))
        self.silence = np.zeros(audio.RATE, dtype=np.int16)

    def test_silence_and_cancellation_never_load_model(self):
        self.assertEqual(audio.transcribe((self.silence,) * 2, lambda: False), "")
        with self.assertRaises(InterruptedError):
            audio.transcribe((self.silence,) * 2, lambda: True)
        self.model_type.assert_not_called()

    def test_pauses_preserve_interjections_and_unaligned_text(self):
        with patch.object(audio, "find_model", return_value=Path("model")):
            recognize = self.model_type.return_value.transcribe
            words = [SimpleNamespace(start=1, end=1.5, word=" Before"),
                     SimpleNamespace(start=4, end=4.5, word=" after")]
            recognize.side_effect = [
                ([SimpleNamespace(start=0, text="Before after", words=words)], None),
                ([SimpleNamespace(start=2, text="Unaligned reply", words=words)], None)]
            result = audio.transcribe((self.silence + 100, self.silence + 100), lambda: False)
        self.assertEqual(result, "[00:01] Mic: Before\n[00:02] PC: Unaligned reply\n[00:04] Mic: after")

    def test_fast_local_requires_opt_in_and_honors_override(self):
        with tempfile.TemporaryDirectory() as tmp, patch.object(audio, "__file__", str(Path(tmp) / "test.py")):
            os.environ.pop("DESK_TRANSCRIPT_MODEL", None)
            os.environ["HF_HUB_CACHE"] = tmp
            for name in ("base.en", "small.en"):
                p = Path(tmp) / ("models--Systran--faster-whisper-" + name) / "snapshots" / "model"
                p.mkdir(parents=True)
                for f in ("model.bin", "config.json", "tokenizer.json"):
                    (p / f).write_bytes(b"fixture")
            self.assertIn("small.en", str(audio.find_model()))
            (Path(tmp) / "fast-local").touch()
            self.assertIn("base.en", str(audio.find_model()))
            os.environ["DESK_TRANSCRIPT_MODEL"] = str(p)
            self.assertIn("small.en", str(audio.find_model()))

    def test_separate_levels_chronology_and_single_threaded_offline(self):
        with patch.object(audio, "find_model", return_value=Path("model")):
            recognize = self.model_type.return_value.transcribe
            recognize.side_effect = [
                ([SimpleNamespace(start=61.9, text=" a quieter speaker ")], None),
                ([SimpleNamespace(start=2, text="PC audio")], None)]
            output = audio.transcribe((self.silence + 100, self.silence + 12000), lambda: False)
        self.assertEqual(output, "[00:02] PC: PC audio\n[01:01] Mic: a quieter speaker")
        self.model_type.assert_called_once_with("model", device="cpu", compute_type="int8",
                                                cpu_threads=1, num_workers=1, local_files_only=True)
        for call in recognize.call_args_list:
            self.assertAlmostEqual(float(call.args[0][0]), 0.08, places=5)
            self.assertTrue(call.kwargs["vad_filter"])

    def test_mid_recognition_cancel_disposes_partial_result(self):
        cancelled = False

        def segments():
            nonlocal cancelled
            yield SimpleNamespace(start=0, text="first")
            cancelled = True
            yield SimpleNamespace(start=1, text="second")

        self.model_type.return_value.transcribe.return_value = (segments(), None)
        with patch.object(audio, "find_model", return_value=Path("model")), self.assertRaises(InterruptedError):
            audio.transcribe((self.silence + 2000, self.silence), lambda: cancelled)

    def test_missing_tokenizer_prevents_network_fallback(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            os.environ["DESK_TRANSCRIPT_MODEL"] = directory
            for name in ("model.bin", "config.json"):
                (path / name).write_bytes(b"x")
            with self.assertRaises(FileNotFoundError):
                audio.find_model()
            (path / "tokenizer.json").write_bytes(b"x")
            self.assertEqual(audio.find_model(), path.resolve())


if __name__ == "__main__":
    unittest.main()
