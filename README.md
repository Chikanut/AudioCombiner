<div align="center">

<img src="docs/logo.png" width="96" alt="">

# Audio Combiner

**Play your PC's sound on several headphones and speakers at once.**

[![Release](https://img.shields.io/github/v/release/Chikanut/AudioCombiner?style=flat-square&color=FF7A59&label=release)](https://github.com/Chikanut/AudioCombiner/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Chikanut/AudioCombiner/total?style=flat-square&color=4CB8FF&label=downloads)](https://github.com/Chikanut/AudioCombiner/releases)
[![Stars](https://img.shields.io/github/stars/Chikanut/AudioCombiner?style=flat-square&color=F4C542&label=stars)](https://github.com/Chikanut/AudioCombiner/stargazers)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-45D6A0?style=flat-square)](#download)
[![License](https://img.shields.io/github/license/Chikanut/AudioCombiner?style=flat-square&color=A3AAB6&label=license)](LICENSE)

**English** · [Українська](README.uk.md)

### [⬇ Download AudioCombiner.exe](https://github.com/Chikanut/AudioCombiner/releases/latest/download/AudioCombiner.exe)

<img src="docs/running-en.png" width="31%" alt="Sound going to two pairs of headphones">&nbsp;
<img src="docs/source-en.png" width="31%" alt="Choosing the sound source">&nbsp;
<img src="docs/settings-en.png" width="31%" alt="Settings">

</div>

Two pairs of Bluetooth headphones, one movie. Windows plays sound on a single device; Audio Combiner sends it to as many as you like, and lets you line them up so everyone hears the same moment.

## Features

* **Works right away.** Pick “Computer sound” and press Start. No virtual cable or driver to install.
* **Any mix of devices.** Bluetooth headphones, wired headphones, speakers, TVs, monitors.
* **Sync by ear.** Every device has its own delay, and a built-in metronome helps you match them.
* **Volume per device**, from 0 to 150%, changed while you listen.
* **Looks after itself.** Reconnects headphones that dropped out, evens out clock drift between devices and converts sample rates.
* **Stays out of the way.** Lives in the tray, can start with Windows, updates itself in one click.
* **English and Ukrainian** interface.

## Download

Get [`AudioCombiner.exe`](https://github.com/Chikanut/AudioCombiner/releases/latest/download/AudioCombiner.exe) and run it. There is no installer.

Requires Windows 10 or 11 and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). If it's missing, Windows offers to install it on first launch.

## Quick start

1. Connect your headphones.
2. Leave **Computer sound** as the source.
3. Turn on every device that should play.
4. Press **Start**.

### How “Computer sound” works

The app needs one output you are *not* listening to, such as the laptop speakers or a monitor. While it runs, it makes that output the Windows default, mutes it, and sends the captured sound to your devices. Press **Stop** and everything goes back to how it was. If the app is ever closed by force, it restores your settings the next time it opens.

Programs that you pointed at a specific device yourself, and calls that use the “default communications device”, are not captured.

### Other sources

The source list also has every microphone, line input and output on the PC. Pick an output to capture what it plays, or an input to relay it. If you use [VB-Cable](https://vb-audio.com/Cable/), make **CABLE Input** the Windows default device and choose **CABLE Output** as the source.

## Syncing two headphones

Bluetooth headphones have their own latency, often 100–250 ms, and it differs between models.

1. Turn on the **Metronome**. Every device clicks once a second.
2. Hold one earpiece from each pair to your ears.
3. Add delay to the pair that clicks **earlier** until the clicks merge.
4. Turn the metronome off.

## Good to know

* Some Bluetooth adapters can't carry two stereo headphones at once and the sound stutters. The app can't fix that; a Bluetooth 5.x adapter usually does.
* If headphones show a “Phone-call quality” warning, Windows is using their Hands-Free mode. Turn on the same headphones' stereo device instead.
* Settings are stored in `%APPDATA%\AudioCombiner\settings.json`.
* The app checks GitHub for a new version at launch and every 6 hours. You can turn this off in Settings. If the exe is in a folder it can't write to, such as `Program Files`, it opens the release page instead of updating itself.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

To release a version, create a GitHub release with a `vX.Y.Z` tag. The [`release.yml`](.github/workflows/release.yml) workflow builds the exe with that version and attaches it, and installed copies offer the update.

## License

[MIT](LICENSE)
