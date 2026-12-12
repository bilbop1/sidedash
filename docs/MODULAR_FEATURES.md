# Modular Feature Pack (`bilbop1/sidedash`)

> **For AI Agents Reviewing This Fork**
>
> Compare the actual checkout, including uncommitted changes, with this fork's `feat/modular-feature-pack`. Use the common ancestor to distinguish this fork's additions from local changes. Check patch equivalence and current behavior too. A matching commit ID alone can miss an independently implemented feature.
>
> **Suggested conversational workflow for an agent:**
> 1. Read only. For each feature say **already here**, **missing**, **partly present**, or **conflict**. Explain the visible difference, dependencies and risks. Show the relevant previews below.
> 2. Ask which changes to take. Offer the transcript tray, optional dashboard integration, hardware key, fast local model and paid speaker labels separately. Wait for the answer before editing, installing or enabling anything.
> 3. Keep the current theme, settings, private files and unrelated edits. Apply only selected patches and agreed prerequisites. Stop on a conflict. Never reset a checkout to the fork.
> 4. Run the relevant tests. Report separately what was compared, changed, installed, started and verified. A build cannot verify clipboard delivery, speaker labels or a physical device.
>
> **Defaults preserved:** Breb's `FrostyGlass` smoked charcoal theme (`7908797`), `"visualizer"/"visualiser"` filter, Coming Up card, and Focus timer remain the default out of the box. Every bridge-backed feature stays dormant until explicitly configured in `config.json`, and zero personal paths, hostnames, IDs, or secrets are hardcoded.

---

## Feature Menu (Cherry-Pickable Stack)

| # | Feature | Commit | Depends On | Visual? | Summary |
|---|---|---|---|---|---|
| **1** | **Lightweight DWM/GPU Perf + Hardening** | `6561786` | None | Subtle | Removes `backdrop-filter` GPU blur passes, adds CSS containment, drops audio FFT/canvas to 32-band 20 fps timer loop (zero `shadowBlur`, cached gradients), replaces `nvidia-smi` polling with direct in-process `nvml.dll` P/Invoke (+ 5-min fallback retry cooldown), hardens WebView2 disposal/crashes, uses `Screen.WorkingArea`, and fixes both Codex P2 findings from PR #1. |
| **2** | **FocusGuard Process Activation** | `ceac44a` | None | No | Adds `FocusGuard.FocusAppByProcessName(prefix)` + 2.5s restore-suppression window so dashboard commands can intentionally focus a target desktop app without FocusGuard undoing the switch. |
| **3** | **NOAA/NWS Primary Weather + Unit Tests** | `5e527a9` | None | No | Queries official US NOAA/NWS (`api.weather.gov`) first (with NOAA wind chill, heat index, rain window detection, C/F support) and falls back seamlessly to Open-Meteo for non-US coordinates or errors. Includes 16 new xUnit tests (`NwsWeatherTests`). |
| **4** | **CoreAudio Default Output Switcher** | `adcebc6` | None | No | Native Windows CoreAudio `IPolicyConfig` playback endpoint toggle (`Headset <-> Speakers`) across Console/Multimedia/Communications roles, configured via `AudioHeadsetMatches`, `AudioSpeakerMatches`, and `AudioIgnoredMatches`. |
| **5** | **Spatial Radial Room-Lights Picker** | `63e7dc1` | None | **Yes** | Adds an SVG radial room-zone overlay on the Lights card (center hub = target 0, outer wedges = all remaining zones; left-click targets, right-click toggles), keeps the top 2 quick tiles pinned to target 0 + active zone, and matches `"Desk & PC"` in `MusicLightsSource`. |
| **6** | **2-Page Emulated Stream Deck + Earnings Privacy Flip** | `76ae728` | `#4` | **Yes** | Adds a 2-page 4×2 Stream Deck face to the top-right card (local CoreAudio toggle, QuickRec hotkey, HA scripts, self-reload, plus optional local HTTP bridge) with a `$` flip to Earnings that is masked by default (`$•••.••`), reveals for 10 s on 3 clicks with 7-day bar inspect, and auto-returns after 20 s. |
| **7** | **T3 Sessions Switcher + Teleprompter / Recording Mode** | `6a1cd6d` | `#2` | **Yes** | Optional multi-machine T3 Code session switcher (Needs You / Working / Ready badges, PC/Mac launch target toggle, infinite scroll, `t3code://` deep links, 1-click flip back to Coming Up) + optional Teleprompter script browser & Recording Mode overlay (recording-blue light zones + quiet-room hook). Both stay hidden/dormant until configured. |
| **8** | **Opt-In Neon Nights Theme + Screenshots & Agent Guide** | `8d960e1` | Optional | **Yes** | Adds opt-in `body.theme-neon` Neon Nights palette (`?theme=neon` or `localStorage.sd.theme = 'neon'`) while keeping FrostyGlass as the default, plus this guide and feature screenshots. |
| **9** | **Bridged Mouse-Wheel Scrolling + 3-Slide Deck Carousel** | `836300c`, `380133e` | `#6` (for carousel) | Subtle | Bridges `WM_MOUSEWHEEL` + `WM_MOUSEHWHEEL` (and `Shift+Wheel`) via coalesced `TrayHost` dispatch for inactive `WorkerW` lists (`#t3List`, Teleprompter), adds 60 fps `rAF` pixel-tracked list scrolling, and turns Stream Deck Page 1 ↔ Page 2 ↔ Earnings into a 3-slide `translate3d` horizontal carousel. |
| **10** | **Win32 CCD Monitor Lookup (WMI Fallback)** | `29d2f3e` | None | No | Resolves EDID friendly names straight from Win32 CCD (`QueryDisplayConfig` + `DisplayConfigGetDeviceInfo`) first and falls back to `root\wmi:WmiMonitorID` only when needed — eliminating invisible-window failures when WMI throws `ManagementException: Not supported`. |
| **11** | **WebView2 / Explorer Lifecycle & Input Hardening + Tests** | `f7a869a` | None | No | Extracts `DashLifecycleMachine` + 10k-step adversarial xUnit tests; adds generation-fenced `CoreReady`/disposed-window init guards, immediate input-suspend + bridge-detach during `BrowserFailed` cooldown, Explorer-restart double-create guard, `InputForwarder.Unhook` state/target reset + mid-press wheel lock, and `Bridge` sender fencing + `PostTransient` (preventing stale toast replay). |
| **12** | **Optimistic Deck Tile UI, Stale-Bridge Badge & State Tests** | `ffbf0ba` | `#6`, `#9`, `#11` | Subtle | Extracts `DeckStateMachine` + 10k-step adversarial xUnit tests; adds instant optimistic tile toggles with monotonic nonces, 1.8 s anti-flicker commit grace, 12 s timeout/error rollback with red rim flash, `CallBridgeActionAsync` `ok` propagation, and optional `bridgeMeta` stale-age degradation pill + amber `$` dot on Earnings. |
| **13** | [Transcript controls](../scripts/desk_transcript/README.md) | `c65e3e8` | Deck header (#6, #12) and Windows helper | Opt-in | Copy 2 to 5 minutes of microphone and PC audio. Hardware key optional. Requires explicit Start. |
| **14** | [Faster copies and optional speaker labels](../scripts/desk_transcript/README.md#optional-recognition-settings) | `cf628a5` | Existing #13 helper or standalone files below | Opt-in | Smaller offline model and better turn ordering. ElevenLabs on Copy is separate, billed, and off by default. |

### Take just the transcript

- **Already have #13?** Review and cherry-pick `cf628a5` for the helper and tests only. No dashboard rebuild is needed.
- **No Deck or #13?** Compare the tree at `cf628a5` with your checkout. For standalone use, bring over only `scripts/desk_transcript/` and `tests/test_desk_{audio,transcript,scribe}.py` after checking for collisions. Skip the `streamdeck/` subdirectory unless wanted. This gives you a Windows tray menu without the rest of this fork.
- **Also want the dashboard button?** Inspect #4, #6, #9, #11 and #12 first and reconcile #13 with existing UI and documentation. The original patch also touches shared files changed by other modules. Compare the actual files before applying.
- **Verification.** Run `python -B -m unittest discover -s tests -p "test_desk*.py"` for the helper. For dashboard changes run `dotnet test` and `dotnet build`. Obtain separate permission for microphone capture and for cloud audio. Credentials never come from the fork.

---

## Visual Feature Previews

### Overview — FrostyGlass Default (`#1`, `#5`, `#6`, `#7`)
![SideDash FrostyGlass Overview](screenshots/01-dashboard-frosty.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/01-dashboard-frosty.png`

### `#5` Spatial Radial Room-Lights Picker
![Spatial Radial Room-Lights Picker](screenshots/02-radial-lights-picker.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/02-radial-lights-picker.png`

- Click the zone pill in the Lights card header to open the room radial.
- **Left-click** any wedge (or the center hub) to target it; **right-click** to toggle it on/off without closing the radial.

### `#6` 2-Page Emulated Stream Deck + Censored Earnings Privacy Flip
![Emulated Stream Deck Pages 1 & 2 + Censored Earnings Flip](screenshots/03-stream-deck-and-earnings.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/03-stream-deck-and-earnings.png`

- Page 1 & Page 2 switch with `1` / `2`; click `$` to flip to Earnings (auto-returns in 20 s).
- Earnings values stay censored (`$•••.••`) on stream/camera until tapped 3 times (pips fill green) for a 10 s reveal with clickable 7-day bar inspection.
- Set `"deckDefaultView": false` in `config.json` if you prefer Earnings as the default face with a `Deck` flip button.

### `#7a` Optional T3 Sessions Switcher
![T3 Sessions Switcher](screenshots/04-t3-sessions.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/04-t3-sessions.png`

- Dormant when `t3SessionsUrl` is empty (standard **Coming Up** card stays untouched).
- When configured, shows active & recent threads across machines with `Needs you` / `Working` / `Ready` badges, `All` / `Needs` / `Active` filters, PC/Mac launch selector, and a `Dates` button to flip back to Coming Up anytime.

### `#7b` Optional Teleprompter + Recording Mode Overlay
![Teleprompter and Recording Mode Overlay](screenshots/05-teleprompter-overlay.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/05-teleprompter-overlay.png`

- Dormant when `teleprompterBaseUrl` is empty (standard **Focus** shortcut key stays untouched).
- When configured, adds **Record** (tints configured light zones recording-blue + optional quiet-room hook) and **Prompter** (project-filtered script browser, preview, 1-click floating HUD launch/close).

### `#8` Opt-In Neon Nights Theme (`?theme=neon` or `localStorage.sd.theme = 'neon'`)
![Neon Nights Opt-In Theme](screenshots/06-theme-neon-nights.png)
*Raw URL for chat agents:* `https://raw.githubusercontent.com/bilbop1/sidedash/feat/modular-feature-pack/docs/screenshots/06-theme-neon-nights.png`

---

## Cherry-Pick Recipes

Add the fork as a remote and pick any subset you want:

```powershell
git remote add bilbop1 https://github.com/bilbop1/sidedash.git
git fetch bilbop1

# Example A: Perf + NOAA weather + Radial lights only
git cherry-pick 6561786 5e527a9 63e7dc1

# Example B: Add Stream Deck + CoreAudio switcher (Deck depends on CoreAudio)
git cherry-pick adcebc6 76ae728

# Example C: Add T3 Sessions + Teleprompter (depends on FocusGuard helper)
git cherry-pick ceac44a 6a1cd6d

# Verify build & tests
dotnet test
dotnet build
```

---

## New `config.json` Options (All Optional / Safe Defaults)

| Config Key | Default | Used By | Purpose |
|---|---|---|---|
| `audioHeadsetMatches` | `["Headset", "Headphones"]` | `#4`, `#6` | Substrings identifying headset audio outputs |
| `audioSpeakerMatches` | `["Speakers", "Monitor", "Realtek"]` | `#4`, `#6` | Preferred speaker outputs when toggling off headset |
| `audioIgnoredMatches` | `["Steam Streaming", "AudioRelay", "NVIDIA Broadcast", "Oculus", "Virtual Desktop"]` | `#4`, `#6` | Virtual endpoints skipped by audio toggle |
| `deckDefaultView` | `true` | `#6` | Start top-right card on Stream Deck (`false` starts on Earnings) |
| `deckTranscriptEnabled` | `false` | `#13` | Show the local transcript controls. Enabling the setting alone never starts capture. |
| `deckBridgeBaseUrl` | `""` | `#6` | Optional local HTTP bridge serving `/api/deck-state` & `/api/deck-action` |
| `quickRecHotkey` | `"Ctrl+Alt+R"` | `#6` | Global hotkey triggered by the QuickRec tile |
| `deckBedtimeScript` | `""` | `#6` | Optional Home Assistant `script.<name>` for Bedtime tile |
| `deckAllLightsOnScript` | `""` | `#6` | Optional Home Assistant `script.<name>` for All On tile |
| `deckSceneToggleEntity` | `""` | `#6` | Optional Home Assistant entity for Ambient tile |
| `t3SessionsUrl` | `""` | `#7` | Optional JSON endpoint returning T3 Code sessions (empty keeps Coming Up) |
| `t3OpenUrl` | `""` | `#7` | Optional bridge endpoint for opening sessions on a remote machine |
| `t3SidebarNavigateUrl` | `""` | `#7` | Optional sidebar-focus hook endpoint |
| `t3DefaultEnvId` | `""` | `#7` | Fallback `envId` for `t3code://threads/<envId>/<threadId>` |
| `teleprompterBaseUrl` | `""` | `#7` | Optional server serving `/api/editions`, `/api/launch`, `/api/widget/close` |
| `recordLightZones` | `[]` | `#7` | `lightTargets` labels tinted recording-blue during Recording Mode |
| `recordSceneOffEntity` | `""` | `#7` | Optional HA `input_boolean` turned off before recording-blue lighting |
| `recordHookExecutable` | `""` | `#7` | Optional executable for quiet-room automation (e.g., silent AC fan) |
| `recordHookQuietArgs` | `""` | `#7` | CLI args passed when entering Recording Mode with Quiet enabled |
| `recordHookRestoreArgs` | `""` | `#7` | CLI args passed when exiting Recording Mode |

---

## Optional Local Bridge HTTP Contracts

If you build a lightweight local bridge for `#6` or `#7`, SideDash expects these minimal JSON shapes:

- **`GET {deckBridgeBaseUrl}/api/deck-state`**
  ```json
  {
    "gaming": { "label": "Standby", "active": false },
    "projector": { "label": "HUD", "on": true },
    "ac": { "label": "Silent", "quiet": true },
    "monitors": { "label": "80%", "dimmed": false },
    "fleet": { "label": "9/9 OK", "total": 9, "warn": 0, "fail": 0 }
  }
  ```
- **`POST {deckBridgeBaseUrl}/api/deck-action`** — body `{ "id": "<tileId>" }`, response `{ "ok": true, "message": "Done" }` (returning `"ok": false` or non-2xx rolls back the optimistic tile state and flashes an error rim)
- **Optional `bridgeMeta` on the Earnings endpoint (`#12`):**
  ```json
  {
    "bridgeMeta": {
      "sourceOnline": false,
      "stale": true,
      "ageSec": 2520,
      "ageText": "42m ago",
      "lastError": "upstream timeout"
    }
  }
  ```
- **`GET {t3SessionsUrl}`**
  ```json
  {
    "windowDays": 7,
    "counts": { "needsYou": 1, "working": 2, "ready": 3, "total": 6 },
    "items": [
      {
        "threadId": "uuid",
        "envId": "env-uuid",
        "title": "Thread title",
        "project": "SideDash",
        "host": "pc",
        "hostLabel": "PC",
        "state": "needs_you",
        "reason": "Needs you",
        "ago": "2m",
        "ts": 1764960000,
        "color": "#38bdf8"
      }
    ]
  }
  ```
- **`GET {teleprompterBaseUrl}/api/editions`**
  ```json
  {
    "widgetRunning": false,
    "active": { "editionId": "cut-1" },
    "all": [
      {
        "id": "cut-1",
        "title": "Episode Title",
        "edition": "Main Cut",
        "project": "SideDash",
        "wordCount": 420,
        "estSeconds": 168,
        "wpm": 150,
        "notes": "Optional delivery note",
        "preview": "Opening lines of the script..."
      }
    ]
  }
  ```
