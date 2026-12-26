<div align="center">
  <img src="docs/images/icon.png" width="104" alt="GVFG icon" />
  <h1>GVFG · Get Voice For Game</h1>
  <p><strong>Turn the audio on your PC into a microphone your game can hear.</strong></p>
  <p>System audio + your microphone + real-time voice effects, mixed into one virtual microphone for in-game voice chat.</p>
  <p><a href="README.md">简体中文</a> · <a href="docs/ARCHITECTURE.md">Architecture</a> · <a href="ROADMAP.md">Roadmap</a></p>
</div>

![GVFG dashboard](docs/images/dashboard.png)

## What is GVFG?

FPS in-game voice chat normally accepts only a recording device, while apps like Kook or Discord keep their voice channels inside their own software. GVFG bridges the gap on Windows: it captures a playback endpoint (loopback), optionally mixes in your microphone through a real-time voice changer, and writes the result to a virtual audio cable's playback side. Your game simply selects the cable's recording side as its microphone.

There are no accounts, channels, cloud services, or network audio uploads. Everything runs locally.

> **Status:** v0.1.0 is a working MVP and requires a separately installed virtual audio cable (VB-CABLE recommended). Per-application capture, a bundled open-source driver, and more are on the [roadmap](ROADMAP.md).

## Features

- **System audio → game microphone** via WASAPI loopback.
- **8 built-in real-time voice presets** with click-to-switch and a cycle hotkey.
- **Fine tuning** of pitch, warmth, echo, and drive on top of any preset.
- **Independent system / microphone controls** and a master gain.
- **48 kHz stereo floating-point mix** with soft-knee limiting and selectable 20 / 30 / 60 ms buffering.
- **Global hotkeys**: `Ctrl + Alt + M` toggles broadcast; `Ctrl + Alt + V` cycles presets.
- **Tray support**, device hot-refresh, local settings persistence, and a built-in three-step guide.

## Quick start

1. Install [VB-CABLE](https://vb-audio.com/Cable/). It exposes `CABLE Input` (playback) and `CABLE Output` (recording).
2. Download the portable x64 zip from Releases, unzip it, and run `GVFG.exe`.
3. In GVFG, set **Virtual microphone** output to `CABLE Input`, choose your music playback device as the **System audio** source, enable sources, pick a voice, and press **Start broadcast**.
4. In your game, select `CABLE Output` as the voice input microphone.

**Hotkeys:** `Ctrl + Alt + M` start/stop · `Ctrl + Alt + V` next voice.

### Echo warning

System loopback captures **everything** playing on the selected device. If your game also outputs there, teammates will hear the game echoed back. In v0.1, send game audio and music to different playback devices, or turn off the System audio switch and use only microphone + voice effects. Per-application capture is the top item on the roadmap.

## Build from source

Requirements: Windows 10/11 x64 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
.\build.cmd -Configuration Release -Publish -Package
```

The script restores, builds, runs the 27 deterministic audio/DSP tests, publishes a self-contained single-file exe, and creates a release zip. See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for details.

## Known limitations

- Requires a virtual audio cable such as VB-CABLE in v0.1 (not bundled).
- System loopback cannot exclude the game; split playback devices for now.
- Windows x64 only.
- No local monitoring / voice preview yet.
- Voice presets are real-time DSP approximations, not AI voice conversion.
- Unsigned binaries may trigger SmartScreen on first launch.
- Bluetooth audio adds extra latency.

## License

GVFG is open source under the [MIT License](LICENSE). Third-party notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). VB-CABLE is a separate product of VB-Audio and is not bundled or redistributed by GVFG.
