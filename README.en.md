<div align="center">
  <img src="docs/images/icon.png" width="104" alt="GVFG icon" />
  <h1>GVFG · Get Voice For Game</h1>
  <p><strong>Turn the audio on your PC into a microphone your game can hear.</strong></p>
  <p>System audio + your microphone + real-time voice effects, mixed into one virtual microphone for in-game voice chat.</p>
  <p><a href="README.md">简体中文</a> · <a href="docs/ARCHITECTURE.md">Architecture</a> · <a href="ROADMAP.md">Roadmap</a> · <a href="https://github.com/luokerking/GVFG/releases/latest">Download</a> · <a href="https://github.com/luokerking/GVFG/issues">Issues</a></p>
</div>

![GVFG dashboard](docs/images/dashboard.png)

## What is GVFG?

FPS in-game voice chat normally accepts only a recording device, while apps like Kook or Discord keep their voice channels inside their own software. GVFG bridges the gap on Windows: it captures a playback endpoint (loopback) or a single application, optionally mixes in your microphone through a real-time voice changer, and writes the result to a virtual audio cable's playback side. Your game simply selects the cable's recording side as its microphone.

There are no accounts, channels, cloud services, or network audio uploads. Everything runs locally.

> **Status:** v0.3.4 is single-instance (closing to the tray and launching again brings back the original window instead of starting another process) and keeps the tray icon with **Show / Start broadcast / Next voice / Exit**, where Exit fully terminates GVFG. If the Windows taskbar runs elevated while GVFG is started normally, Windows blocks the tray icon; GVFG detects the mismatch and offers an elevated restart (UAC). It still requires installing the free standard VB-CABLE once (donationware for personal use, not bundled); GVFG detects it automatically, picks the app that is playing, and is ready for the **Start** button without a setup wizard. Per-application process-tree capture needs Windows 10 2004+. A bundled open-source driver, a built-in soundboard, customizable hotkeys, and more are on the [roadmap](ROADMAP.md).

> **Tested (2026-12-26):** the maintainer reports successful voice-chain sessions in **CS2, VALORANT and KOOK** with no issues found. Feedback on Windows 10 2004 and more games is welcome.

## Features

- **Open and go** — one large Start button, automatic virtual-cable detection, and automatic selection of the app that is currently playing. Detailed tuning lives behind **Advanced mixing**.
- **Two capture scopes for system audio**
  - **Application (recommended, Windows 10 build 19041+):** capture only the chosen music player/browser and its child processes via Windows Process Loopback. Game audio, teammates, and notifications are not included.
  - **Playback device:** capture everything rendered to a chosen endpoint via WASAPI loopback.
- **Real-time voice changer** with 8 built-in presets and click-to-switch in the middle of a broadcast.
- **Fine tuning** of pitch, warmth, echo, and drive on top of any preset.
- **Independent system / microphone controls** and a master gain.
- **48 kHz stereo floating-point mix** with soft-knee limiting and selectable 20 / 30 / 60 ms buffering.
- **Global hotkeys**: `Ctrl + Alt + M` toggles broadcast; `Ctrl + Alt + V` cycles presets.
- **Tray support**, device/application hot-refresh, local settings persistence, and a built-in three-step guide.

## Quick start

1. On the GVFG home screen, press **Download free official version** if no virtual cable is installed yet. GVFG downloads the free standard VB-CABLE package itself (no browser involved), extracts it and launches the official installer (donationware; free for personal use, donation optional). Confirm elevation once; GVFG notices the new `CABLE Input` automatically and finishes setup by itself.
2. Download the portable x64 zip from [Releases](https://github.com/luokerking/GVFG/releases/latest), extract the **whole folder**, then run `GVFG.exe`. Keep the five native DLLs that ship beside it in the same folder; the folder needs no .NET install and does not unpack to `%TEMP%` at startup.
3. Play something in a music app or browser. On first run GVFG selects the playing application, enables its audio, and uses the default microphone.
4. Press **Start**. To change apps, levels, or voice presets, open **Advanced mixing**; daily use needs nothing else.
5. In your game, select `CABLE Output` as the voice input microphone.

**Hotkeys:** `Ctrl + Alt + M` start/stop · `Ctrl + Alt + V` next voice.

### Echo warning

Application capture includes only the selected application's process tree, so the game audio on the same headset is not sent back to the microphone. With **Whole playback device** capture, **everything** playing on the selected device is captured; if your game also outputs there, teammates will hear the game echoed back. In that mode, send game audio and music to different playback devices, or turn off System audio and use only microphone + voice effects.

## Build from source

Requirements: Windows 10/11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
.\build.cmd -Configuration Release -Publish -Package
```

The script restores, builds, runs the 27 deterministic audio/DSP tests, publishes a self-contained folder (exe + five native DLLs, no `%TEMP%` extraction at startup), and creates a release zip. See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for details.

## Known limitations

- Requires a virtual audio cable such as VB-CABLE (not bundled). After its one-time installer, GVFG auto-detects and configures it.
- Application capture requires Windows 10 2004 (build 19041) or later; older systems can use whole-device capture only.
- Apps without an active audio session and without a main window may not appear in the application list until they start playing audio; press refresh after starting playback.
- Windows x64 only; the UI is currently Simplified Chinese only.
- No local monitoring / voice preview yet, and no built-in soundboard yet.
- Voice presets are real-time DSP approximations, not AI voice conversion.
- Unsigned binaries may trigger SmartScreen on first launch.
- Bluetooth audio adds extra latency.

## License

GVFG is open source under the [MIT License](LICENSE). Third-party notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). VB-CABLE is a separate product of VB-Audio and is not bundled or redistributed by GVFG.
