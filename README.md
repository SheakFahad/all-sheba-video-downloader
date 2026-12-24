# All Sheba Video Downloader

A small Windows app that downloads public videos from YouTube and Facebook. Paste a link, choose a quality, press Download.

## Features

- Video up to 1080p, best available up to 4K, or MP3 audio only
- Prefers H.264 video with AAC sound, which most players can open
- One-click Setup with everything included, no commands to type
- Checks for a newer yt-dlp once a day

## Requirements

64-bit Windows 10 or 11, and an internet connection.

## Build

The app uses the C# compiler that ships with Windows. Run in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1
```

The build needs a folder with `ffmpeg.exe`, `ffprobe.exe`, `deno.exe` and an unpacked `yt-dlp-<version>` folder. An installed copy of the app already has one, and the script uses it by default. Pass `-Tools <folder>` to use another.

It creates `All Sheba Video Downloader Setup.exe` and a zip to share, next to the `source` folder. These files are too large for the repository, so they are not included here.

## Files

| File | Purpose |
|---|---|
| `source/VideoDownloader.cs` | The app |
| `source/Setup.cs` | The installer |
| `source/build.ps1` | Builds the app, Setup and zip |
| `source/Install korar niyom.txt` | Install guide in Bangla (Latin letters) |

## Built with

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [FFmpeg](https://ffmpeg.org) and [Deno](https://github.com/denoland/deno). Each has its own license.

Download only videos you own or have permission to save.
