# Desk Transcript for Windows

Keep a rolling five minutes of the default microphone and the audio playing through the default output. A tap transcribes the last two minutes in English. Use the arrow or hold the button to choose two, three, four or five minutes. Each timestamp starts from the beginning of the selection. Mic and PC identify audio sources. Other playback devices are outside the buffer.

## Choose the parts you want

| Part | What changes | Who needs it |
| --- | --- | --- |
| Windows helper | Tray menu with 2 to 5 minute history | Runs on its own without the dashboard |
| Fast local | Prefers a smaller cached English model on Copy | Optional speed versus accuracy tradeoff |
| ElevenLabs on Copy | Adds a speaker number per source with Scribe v3 | Optional, off until configured separately |
| Dashboard button | Tap or hold the Deck header | Requires the Deck modules and explicit opt-in |
| Physical key | Tap or hold a Stream Deck key | Optional [plugin](streamdeck/README.md), independent of the dashboard |

## Privacy and cost

Install only with the knowledge and consent of everyone whose audio will be captured. This includes call participants. The helper is off until someone presses Start. While active it keeps audio in memory, including during games and streams. The Windows tray icon shows capture state. Locking clears the buffer and suspends capture until unlock. Stop clears the buffer and disables login resume.

Recognition defaults to an offline, idle-priority CPU process launched only on Copy. A copy uses more memory and CPU than buffering. No GPU is required. The helper writes settings and short status messages on disk, with no recording or transcript files. A successful copy **replaces the clipboard**. It opts into Windows clipboard history if enabled and requests exclusion from cloud clipboard. Other software with clipboard access can still read the text. Stopping does not remove previous clipboard entries.

**Cloud mode changes where selected audio goes.** Every Copy, including a hardware key tap, sends the selected microphone and playback tracks separately to ElevenLabs. A digitally silent track is skipped. One five-minute selection can bill ten minutes of audio. Repeating a request can bill again. A lock or Stop cannot undo a completed upload. Normal provider retention applies. See the [request and logging settings](https://elevenlabs.io/docs/api-reference/speech-to-text/convert) and [pricing](https://elevenlabs.io/pricing/api). No background streaming.

## Install

Use Windows x64 with a working default microphone, WASAPI output and desktop microphone access. Use a normal desktop Python installation with python.exe and pythonw.exe in the same directory. The installer uses the active environment and records the pythonw.exe path. Keep that environment in place. The launcher compiles with the Windows .NET Framework compiler.

1. From this folder install the dependencies with `python -m pip install -r requirements.txt`. Use an isolated environment when possible.
2. Provide a local CTranslate2 faster-whisper model with model.bin, config.json and tokenizer.json. Set the user environment variable `DESK_TRANSCRIPT_MODEL` to its full directory or use the existing Hugging Face cache. Supported cache choices in preference order are small.en, base.en, small, base and tiny.en under Systran. If needed, an optional one-time download with network access is `python -c "from huggingface_hub import snapshot_download; snapshot_download('Systran/faster-whisper-small.en')"`. The installer and capture worker do not fetch a model.
3. Run `.\install.ps1` from PowerShell. Use `-AtLogin` to register per-user resume after an explicit Start. The default installation is `%LOCALAPPDATA%\DeskTranscript`. Stop a running helper before updating.
4. For the optional Sidedash control set `"deckTranscriptEnabled": true` in `%LOCALAPPDATA%\Sidedash\config.json` and restart Sidedash. The default is false. Open the Deck header options and press Start. The standalone helper also provides `DeskTranscript.exe menu`. For a physical key see [Stream Deck](streamdeck/README.md).

## Optional recognition settings

- **Fast local.** Install with `-FastLocal` to prefer cached `base.en` over `small.en`. The explicit model directory still takes priority. To revert, remove the empty `fast-local` marker from the installed helper directory. The next Copy uses the original preference. Lower latency may cost words, especially with overlapping or noisy speech.
- **Cloud on Copy.** Keep the local model for fallback. From the **installed** helper directory use `python -B desk_scribe.py enable` only after everyone agrees to cloud processing. Enter a dedicated restricted ElevenLabs key in the hidden prompt. It needs Speech to Text and User Read, an active plan, available credits and overages disabled. Setup checks the plan. The first actual request checks transcription access. Windows protects the key for the current user with DPAPI. Other software running as that user may also decrypt it. Never share the file or key.
- **Switch back.** Use `python -B desk_scribe.py status` to check the setting and `python -B desk_scribe.py disable` to remove the protected key. Stop clears audio. The cloud preference persists across Stop and app upgrades until explicitly disabled.

In cloud mode, `PC 1` and `PC 2` are estimated voices within one clip. `Mic 1` has its own independent numbering. Numbers can change between copies, and `?` means unassigned. The helper checks the plan before upload and reserves a conservative credit estimate for the selected length. The provider's disabled overages setting is the spending limit. If quota, access or a response fails, the helper transcribes both inputs locally. It never retries a paid request or publishes a partial result. A successful upload can still cost credits even when the other channel fails or the clipboard changes.

## Verify or remove

Allow a full selection to accumulate. Use a consenting test phrase on each input and verify the pasted result in a private editor. Verify Stop, lock and device changes with harmless material. Check that copy is unavailable with insufficient history. A request is not proof of clipboard delivery. For automated checks from the repository root use `python -B -m unittest discover -s tests -p "test_desk*.py"`. These do not record real audio.

To uninstall, Stop from the menu and wait for the tray icon to close. Disable the Sidedash setting, remove the DeskTranscript value from the current user's Software\Microsoft\Windows\CurrentVersion\Run key if installed, then remove the helper folder and optional key. The Python environment and model cache may be used by other apps.
