# Desk Transcript for Stream Deck

This Windows key requires Stream Deck 6.4 or later and the Desk Transcript helper installed for the same Windows account. No Node.js, Python or third-party library is required by the key at runtime.

**Tap** when the key reads **Copy 2m** to request the full last two minutes as text. **Hold for at least 450 ms and release** to open the desktop selector with 2, 3, 4 and 5 minutes plus explicit Start and Stop. A hold still works while capture is off. Loading the plugin never starts recording. Session lock clears the audio buffer. The helper rechecks eligibility at dispatch. There is no game or stream restriction.

The key reads only the local status file, displays fixed labels and seconds of available history, and invokes one of two commands in the current user's LocalAppData folder. It never forwards a transcript or reads the clipboard. The helper must handle `DeskTranscript.exe copy 2` and `DeskTranscript.exe menu`. A missing or stale heartbeat means Off. An early tap, missing helper or rejected launch shows an alert. The button requests a copy and does not independently verify clipboard delivery.

## Install and verify

- A packaged build produces `build/org.bilbop.desktranscript.streamDeckPlugin`. Install on the same computer as the helper. An alternative for an agent-managed local setup is the staging switch below. Choose one installation method.
- After the next normal Stream Deck launch, the action appears under **Desk Transcript → Copy Transcript**. Assign it to a free key on the intended profile. The installer preserves existing assignments. Do not replace a populated key without permission. Keep the action's dynamic title visible.
- The source build script uses the stock Windows .NET Framework compiler. `build.ps1` compiles and runs mocked checks. `-Pack` also runs Elgato's [official pack command](https://docs.elgato.com/streamdeck/cli/commands/pack/) via a pinned npm development tool. `-Stage` adds a new verified plugin folder while Stream Deck is closed, refuses an existing installation and leaves the app closed. No profile files or startup tasks are written.
- Optional `verify_host.py` checks the packaged archive and tests [registration and key appearance](https://docs.elgato.com/streamdeck/sdk/references/websocket/plugin/) against a temporary local mock host. It needs Python and websockets 15 for development only. It never sends key presses or invokes the desktop helper.

Hardware assignment and end-to-end clipboard operation require a connected device, an assigned key and a ready helper. Mock checks cannot certify them.
