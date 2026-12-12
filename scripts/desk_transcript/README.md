# Desk Transcript for Windows

Keep a rolling five minutes of the default microphone and the audio playing through the default output. A tap transcribes the last two minutes in English. Use the arrow or hold the button to choose two, three, four or five minutes. Each line has a time within the selection and a Mic or PC label. These identify sources, not speakers. Audio routed to another playback device is outside the buffer.

## Privacy and cost

Install only with the knowledge and consent of everyone whose audio will be captured. This includes call participants. The helper is off until someone presses Start. While active it keeps audio in memory, including during games and streams. The Windows tray icon shows capture state. Locking clears the buffer and suspends capture until unlock. Stop clears the buffer and disables login resume.

Speech recognition runs locally on demand in a separate idle-priority CPU process. A copy uses more memory and CPU than buffering. No GPU, network service or cloud speech API is required. The helper writes settings and short status messages on disk, with no recording or transcript files. A successful copy **replaces the clipboard**. It opts into Windows clipboard history if enabled and requests exclusion from cloud clipboard. Other software with clipboard access can still read the text. Stopping does not remove previous clipboard entries.

## Install

Use Windows x64 with a working default microphone, WASAPI output and desktop microphone access. Use a normal desktop Python installation with python.exe and pythonw.exe in the same directory. The installer uses the active environment and records the pythonw.exe path. Keep that environment in place. The launcher compiles with the Windows .NET Framework compiler.

1. From this folder install the dependencies with `python -m pip install -r requirements.txt`. Use an isolated environment when possible.
2. Provide a local CTranslate2 faster-whisper model with model.bin, config.json and tokenizer.json. Set the user environment variable `DESK_TRANSCRIPT_MODEL` to its full directory or use the existing Hugging Face cache. Supported cache choices in preference order are small.en, base.en, small, base and tiny.en under Systran. If needed, an optional one-time download with network access is `python -c "from huggingface_hub import snapshot_download; snapshot_download('Systran/faster-whisper-small.en')"`. The installer and capture worker do not fetch a model.
3. Run `.\install.ps1` from PowerShell. Use `-AtLogin` to register per-user resume after an explicit Start. The default installation is `%LOCALAPPDATA%\DeskTranscript`. Stop a running helper before updating.
4. For the optional Sidedash control set `"deckTranscriptEnabled": true` in `%LOCALAPPDATA%\Sidedash\config.json` and restart Sidedash. The default is false. Open the Deck header options and press Start. The standalone helper also provides `DeskTranscript.exe menu`. For a physical key see [Stream Deck](streamdeck/README.md).

## Verify or remove

Allow a full selection to accumulate. Use a consenting test phrase on each input and verify the pasted result in a private editor. Verify Stop, lock and device changes with harmless material. Check that copy is unavailable with insufficient history. A request is not proof of clipboard delivery. For automated checks from the repository root use `python -B -m unittest discover -s tests -p "test_desk*.py"`. These do not record real audio.

To uninstall, Stop from the menu and wait for the tray icon to close. Disable the Sidedash setting, remove the DeskTranscript value from the current user's Software\Microsoft\Windows\CurrentVersion\Run key if installed, then remove the helper folder and optional key. The Python environment and model cache may be used by other apps.
