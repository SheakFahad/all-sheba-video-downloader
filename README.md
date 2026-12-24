# All Sheba Video Downloader

A free **all video downloader for Windows**. Save public videos from YouTube, Facebook and more in HD, up to 4K, or as MP3. Paste a link, choose a quality, press Download.

## Download

**[Download Setup.exe](https://github.com/SheakFahad/all-sheba-video-downloader/releases/latest/download/All.Sheba.Video.Downloader.Setup.exe)** (about 141 MB) · [All versions](https://github.com/SheakFahad/all-sheba-video-downloader/releases)

Needs 64-bit Windows 10 or 11, and an internet connection.

1. Double-click the Setup file. The app opens by itself when it is ready.
2. The app is not code-signed, so Windows may show "Windows protected your PC". If you downloaded it from this page, choose **More info**, then **Run anyway**.
3. Copy a video link, press **Paste**, choose a quality, press **Download**. The video is saved in your Downloads folder.

If downloads stop working, press **Update** in the app. To remove the app, open Settings > Apps > Installed apps.

## Features

- Video up to 1080p, best available up to 4K, or MP3 audio only
- Prefers H.264 video with AAC sound, which most players can open
- One-click Setup with everything included, no commands to type
- Checks for a newer yt-dlp once a day

## Build

The app uses the C# compiler that ships with Windows. Run in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1
```

The build needs a folder with `ffmpeg.exe`, `ffprobe.exe`, `deno.exe` and an unpacked `yt-dlp-<version>` folder. An installed copy of the app already has one, and the script uses it by default. Pass `-Tools <folder>` to use another.

It creates `All Sheba Video Downloader Setup.exe` and a zip to share, next to the `source` folder. These files are too large for the repository, so Setup.exe is on the Releases page instead.

## Files

| File | Purpose |
|---|---|
| `source/VideoDownloader.cs` | The app |
| `source/Setup.cs` | The installer |
| `source/build.ps1` | Builds the app, Setup and zip |
| `source/Install korar niyom.txt` | Install guide in Bangla (Latin letters) |
| `.github/workflows/release.yml` | Builds and tests Setup.exe on GitHub, then adds it to a release |

## Built with

[yt-dlp](https://github.com/yt-dlp/yt-dlp), [FFmpeg](https://ffmpeg.org) and [Deno](https://github.com/denoland/deno). Setup.exe includes them, each under its own license. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Fair use

Download only videos you own or have permission to save, and follow the terms of the site they come from. This app is not made or endorsed by YouTube or Facebook.
