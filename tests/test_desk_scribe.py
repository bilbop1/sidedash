"""No real account, network, audio device, model weights or clipboard."""
import json
from pathlib import Path
import tempfile
import threading
from unittest import TestCase
from unittest.mock import Mock, patch

import numpy as np

from scripts.desk_transcript import desk_scribe as s
from scripts.desk_transcript import desk_worker as w


def word(start, text, speaker="speaker_0"):
    return dict(type="word", start=start, end=start + 0.2, speaker_id=speaker, text=text)


class Scribe(TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        (self.root / "enabled").touch()
        self.config = self.root / "elevenlabs.dpapi"
        self.tracks = tuple(np.full(120 * s.RATE, i, dtype="<i2") for i in (12, 24))
        self.plan = dict(character_count=5, character_limit=1000, status="active",
                         allowed_to_extend_character_limit=False)

    def test_local_default_and_disabled_never_use_cloud(self):
        cloud = Mock(side_effect=AssertionError("Unexpected cloud call"))
        for configure in (False, True):
            if configure:
                self.config.touch()
                with patch.object(s, "CONFIG", self.config):
                    self.assertEqual(s.main(["disable"]), 0)
            out = w.recognize_tracks(self.tracks, self.root, lambda: True, lambda *_: "test", cloud)
            self.assertEqual(out, ("test", False))
        cloud.assert_not_called()

    def test_invalid_selection_and_silent_tracks_never_use_network(self):
        with patch.object(s, "check_plan") as check:
            a, b = self.tracks
            with self.assertRaises(ValueError):
                s.transcribe((a[:-1], b), lambda: True, "fixture")
            for a in self.tracks:
                a.fill(0)
            self.assertEqual(s.transcribe(self.tracks, lambda: True), "")
            check.assert_not_called()

    def test_two_requests_in_parallel_exact_pcm_and_source_scoped_speakers(self):
        barrier = threading.Barrier(2, timeout=4)
        def fake(key, path, body=None, boundary=None, allowed=None):
            self.assertEqual(key, "fixture")
            if path == "/v1/user/subscription":
                return self.plan
            self.assertTrue(allowed())
            self.assertEqual(path, "/v1/speech-to-text")
            head, sample = body.split(b"application/octet-stream\r\n\r\n")
            self.assertIn(b"scribe_v3", head)
            self.assertIn(b"pcm_s16le_16", head)
            self.assertIn(b'name="diarize"\r\n\r\ntrue', head)
            barrier.wait()
            raw = sample.removesuffix(f"\r\n--{boundary}--\r\n".encode())
            if raw == self.tracks[0].tobytes():
                return {"words": [word(2, "Why"), word(2.3, "?"), word(9, "Thanks.")]}
            self.assertEqual(raw, self.tracks[1].tobytes())
            return {"words": [word(1, "Hello."), {"type": "spacing"}, word(4, "Because", "speaker_1"),
                              word(4.4, "yes.", "speaker_1"), word(62, "OK.", None)]}
        with patch.object(s, "_request", side_effect=fake) as request:
            text = s.transcribe(self.tracks, lambda: True, "fixture")
            self.assertEqual(request.call_count, 3)
            self.assertEqual(text, "[00:01] PC 1: Hello.\n[00:02] Mic 1: Why?\n"
                                   "[00:04] PC 2: Because yes.\n[00:09] Mic 1: Thanks.\n[01:02] PC ?: OK.")

    def test_silent_channel_not_sent(self):
        self.tracks[0].fill(0)
        with patch.object(s, "check_plan"), patch.object(s, "_upload", return_value={"words": []}) as upload:
            self.assertEqual(s.transcribe(self.tracks, lambda: True, "fixture"), "")
            upload.assert_called_once()
            self.assertIs(upload.call_args.args[1], self.tracks[1])

    def test_meter_fails_closed(self):
        for change in ({"status": "past_due"}, {"character_count": 1000}, {"character_count": 901},
                       {"allowed_to_extend_character_limit": None}, {"allowed_to_extend_character_limit": True}):
            with patch.object(s, "_request", return_value=self.plan | change) as req:
                with self.assertRaises(s.Unavailable):
                    s.transcribe(self.tracks, lambda: True, "fixture")
                req.assert_called_once_with("fixture", "/v1/user/subscription")

    def test_stop_lock_or_disable_prevents_upload_or_commit(self):
        for item in ("enabled", "stop.json", "locked", "elevenlabs.dpapi"):
            (self.root / "enabled").touch()
            (self.root / "stop.json").unlink(missing_ok=True)
            self.config.touch()
            safe = [True]
            def disconnect(*args):
                if item == "locked":
                    safe[0] = False
                elif item == "stop.json":
                    (self.root / item).touch()
                else:
                    (self.root / item).unlink()
                return {"words": [word(1, "secret")]}
            self.tracks[0].fill(0)
            with patch.object(s, "_upload", side_effect=disconnect), patch.object(s, "check_plan"), \
                    patch.object(s, "read_key", return_value="fixture"):
                with self.assertRaises(InterruptedError):
                    w.recognize_tracks(self.tracks, self.root, lambda: safe[0], self.fail, s.transcribe)
        with patch.object(s.http.client, "HTTPSConnection") as conn:
            with self.assertRaises(InterruptedError):
                s._request("fixture", "/noop", b"audio", "abc", lambda: False)
            conn.return_value.request.assert_not_called()

    def test_no_partial_clipboard_or_cloud_retry(self):
        self.config.touch()
        def partial(key, samples, allowed):
            if samples is self.tracks[0]:
                return {"words": [word(4, "partial")]}
            raise TimeoutError()
        with patch.object(s, "read_key", return_value="fixture"), patch.object(s, "check_plan"), \
                patch.object(s, "_upload", side_effect=partial) as upload:
            fallback = Mock(return_value="local")
            self.assertEqual(w.recognize_tracks(self.tracks, self.root, lambda: True, fallback, s.transcribe),
                             ("local", True))
            self.assertEqual(upload.call_count, 2)
            self.assertIs(fallback.call_args.args[0], self.tracks)
            self.assertEqual(len(list(self.root.iterdir())), 2)

    def test_invalid_or_incomplete_response(self):
        for response in ({"words": [], "text": "unusable"}, {"words": [word(float("nan"), "a")]},
                         {"words": [word(900, "b")]}, {"words": [word(1, "\0")]}):
            with self.assertRaises(s.Unavailable):
                s._words("Mic", response, 120)

    def test_redirect_does_not_forward_key(self):
        with patch.object(s.http.client, "HTTPSConnection") as conn:
            response = conn.return_value.getresponse.return_value
            response.status = 302
            with self.assertRaises(s.Unavailable):
                s.check_plan("fixture")
            self.assertEqual(conn.call_count, 1)
            conn.return_value.close.assert_called_once()
            response.status = 200
            response.read.return_value = json.dumps(self.plan).encode()
            self.assertEqual(s.check_plan("fixture"), (5, 1000))

    def test_windows_private_config_round_trip(self):
        import sys
        if sys.platform != "win32":
            self.skipTest("Windows DPAPI")
        with patch.object(s, "CONFIG", self.config), patch.object(s, "check_plan"):
            synthetic = "EXAMPLE" * 6
            s.enable(synthetic)
            self.assertEqual(s.read_key(), synthetic)
            self.assertNotIn(synthetic.encode(), self.config.read_bytes())
