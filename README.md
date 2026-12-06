# SnappiSnippy

A small Windows 11 tray app for screenshots and screen recordings.

## Features

- **Screenshots** of the full screen (the monitor your pointer is on) or a dragged area.
- **Video clips** (H.264 MP4, 30 fps, no audio) of the full screen or an area.
- **Mouse pointer** on or off, with an optional **Enhance pointer** mode: bigger (100-500%) with a coloured
  border that follows the pointer's shape. The pointer is remembered where it was when you pressed the shortcut.
- **Global shortcut** (default Ctrl+Shift+S, configurable) opens a small capture toolbar. Also available from the tray icon.
- **Separate default folders** for screenshots and videos. If no folder is set, a Save As dialog appears.
  Files are named `screenshot_{ddmmyyyy}_{nn}` and `video_{ddmmyyyy}_{nn}`.
- Screenshots are also copied to the clipboard (optional), and a toast with a thumbnail confirms every capture.
- While recording, the Stop bar is excluded from the capture, so it can sit on top of a full-screen recording
  without appearing in the video.
- Optional start with Windows. PNG or JPG for screenshots.

## Requirements

- Windows 11 (Windows 10 2004+ should also work)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build, or the .NET 10 Desktop Runtime to run a published build

## Build and run

```powershell
dotnet build
dotnet run --project src/SnappiSnippy
```

## Publish a single-file exe

```powershell
dotnet publish src/SnappiSnippy -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

Run `dist\SnappiSnippy.exe` from where you want to keep it. With "Start with Windows" on, that location is
registered in your startup list. Debug builds never touch the startup list.

## Settings and logs

Stored in `%AppData%\SnappiSnippy\`: `settings.json` and `error.log`.

## Notes

- The app is unsigned and uses a global hotkey and screen capture, so some security tools may flag it as a
  false positive. Add an exclusion for the folder you run it from if that happens.
- DRM-protected video may record as black. That is a Windows limitation.
- `tools/make-icons.ps1` regenerates the app icons.

## Download

Get the latest build from the [Releases](../../releases) page. There are two files:

- `SnappiSnippy-<version>-win-x64.exe` - small (about 25 MB). Needs the
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed.
- `SnappiSnippy-<version>-win-x64-standalone.exe` - larger, needs nothing installed.

The app is not code-signed, so Windows SmartScreen may show "Windows protected your PC" the first time.
Choose **More info** then **Run anyway**. Compare the file against `SHA256SUMS.txt` from the release if you
want to check it downloaded intact.

## Versions

Releases are numbered with [semantic versioning](https://semver.org) and listed in [CHANGELOG.md](CHANGELOG.md).
The version is shown in Settings and in the tray icon's tooltip. To change it, edit `<Version>` in
`src/SnappiSnippy/SnappiSnippy.csproj`.

## Contributing

You are welcome to fork this project and change it for your own use. It is shared as-is, and I am not
accepting pull requests or monitoring issues.

## License

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Developer switches

For testing only: `--dev` (isolated copy: no single-instance check, hotkey or startup entry),
`--settings-file <path>`, `--open-settings`, `--open-toolbar`, `--capture-now [folder]`,
`--capture-area-now [folder]`, `--record-now <seconds> <folder> [x y w h]`, `--pointer-demo <png>`,
`--toast-demo <image>`.
