"""Optional Windows integration check with websockets 15. Never sends a key event."""
import asyncio
import json
from pathlib import Path
import subprocess
import zipfile

from websockets.asyncio.server import serve


BUILD = Path(__file__).resolve().parent / "build"
BUNDLE = "org.bilbop.desktranscript"
PLUGIN = BUILD / (BUNDLE + ".sdPlugin")


def check_installer():
    with zipfile.ZipFile(BUILD / (BUNDLE + ".streamDeckPlugin")) as package:
        entries = {e.filename for e in package.infolist() if not e.is_dir()}
        expected = {p.relative_to(BUILD).as_posix() for p in PLUGIN.iterdir()}
        assert entries == expected
        for entry in expected:
            assert package.read(entry) == (BUILD / entry).read_bytes()


async def check_plugin():
    verified = asyncio.Event()

    async def mock(stream):
        handshake = json.loads(await stream.recv())
        assert handshake == {"event": "registerPlugin", "uuid": "mock"}
        msg = dict(event="willAppear", action=BUNDLE + ".copy", context="fake", payload={})
        await stream.send(json.dumps(msg))
        result = json.loads(await stream.recv())
        assert result["context"] == "fake" and result["event"] == "setTitle"
        assert result["payload"]["target"] == 0
        msg["event"] = "willDisappear"
        await stream.send(json.dumps(msg))
        verified.set()
        await stream.close()

    async with serve(mock, "127.0.0.1", 0, close_timeout=0.5) as server:
        port = str(server.sockets[0].getsockname()[1])
        child = await asyncio.create_subprocess_exec(
            str(PLUGIN / "DeskKey.exe"), "-port", port, "-pluginUUID", "mock",
            "-registerEvent", "registerPlugin", "-info", "{}",
            creationflags=subprocess.CREATE_NO_WINDOW,
        )
        try:
            await asyncio.wait_for(verified.wait(), 4)
            code = await asyncio.wait_for(child.wait(), 4)
            assert code == 0, code
        finally:
            if child.returncode is None:
                child.kill()
                await child.wait()


if __name__ == "__main__":
    check_installer()
    asyncio.run(check_plugin())
    print("Verified package contents, local registration, key title and exit on host disconnect.")
