"""No devices, clipboard, private speech, model load or persistent workers."""
import json
from pathlib import Path
import tempfile
import threading
import time
import unittest
from unittest.mock import patch

from scripts.desk_transcript import desk_worker as w


class Ring:
    closed = False
    def start(self): pass
    def seconds(self): return 300
    def check(self): pass
    def close(self): self.closed = True
    def snapshot(self, minutes): return minutes


class Commands(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name)

    def status(self, **change):
        d = dict(session="abc", updated=time.time(), seconds=300, state="ready")
        d.update(change)
        w.write_json(self.path/"status.json", d)

    def test_lengths_and_session(self):
        self.status()
        for m in range(2,6):
            self.assertTrue(w.request(self.path,"copy",m))
            self.assertEqual(w.take(self.path,"abc","copy"),m)
        for m in (1, 6, 2.0, True, "2"):
            self.assertFalse(w.request(self.path,"copy",m))
        w.request(self.path,"copy",3)
        self.assertIsNone(w.take(self.path,"other","copy"))
        self.assertFalse(w.request(self.path,"start"))
        self.status(seconds=119)
        self.assertFalse(w.request(self.path,"copy"))
        self.status(updated=time.time()-12)
        self.assertFalse(w.request(self.path,"copy"))
        self.status(state="copying")
        self.assertFalse(w.request(self.path,"copy"))
        self.assertTrue(w.request(self.path,"stop"))

    def test_locked(self):
        self.assertEqual(w.serve(lambda: self.fail("capture opened"), self.path, lambda: False),3)

    def test_lock_during_recording(self):
        ring = Ring()
        states=iter([True,True,True,False])
        self.assertEqual(w.serve(lambda:ring,self.path,lambda:next(states)),3)
        self.assertTrue(ring.closed)
        self.assertEqual(w.read_json(self.path/"status.json")["seconds"],0)

    def test_stop_disables_resume(self):
        self.status(state="paused")
        (self.path/"enabled").touch()
        self.assertTrue(w.request(self.path,"stop"))
        self.assertFalse((self.path/"enabled").exists())

    def test_copy_and_abort(self):
        for case in ("clean","stop","paused","busy","silent"):
            ring=Ring()
            logs=[]
            seen=[]
            count=[0]
            class Speech:
                text="" if case=="silent" else "[00:02] Mic: fixture"
                thread=threading.Thread()
                def __init__(self,m): seen.append(m)
                def close(self): seen.append("closed")
            def advance(_):
                count[0]+=1
                if count[0]==1:
                    self.assertTrue(w.request(self.path,"copy",4))
                if count[0]==(2 if case=="stop" else 3):
                    w.request(self.path,"stop")
                if count[0]>4: raise RuntimeError()
            class User:
                @staticmethod
                def GetClipboardSequenceNumber(): return 9 if case=="busy" and count[0]>1 else 7
            def allowed(): return case!="paused" or count[0]<2
            def clipboard(text, valid):
                if not valid(): return False
                logs.append(text)
                return True
            with patch.object(w.time,"sleep",advance), patch.object(w.ctypes,"windll",create=True) as win:
                win.user32=User
                result=w.serve(lambda:ring,self.path,allowed,Speech,clipboard)
            self.assertEqual(result,3 if case=="paused" else 0)
            self.assertEqual(seen,[4,"closed"])
            self.assertTrue(ring.closed)
            self.assertEqual(logs,[Speech.text] if case=="clean" else [])
            for file in self.path.iterdir():
                self.assertNotIn("fixture",file.read_text(encoding="utf8"))

if __name__=="__main__":
    unittest.main()
