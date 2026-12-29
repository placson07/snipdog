# SnipDog

A lightweight, single-file Windows screenshot, annotation, scrolling capture, and offline OCR tool — **~155 KB**, ultra-low RAM, zero installer, zero admin rights required, and **100% free & open source (MIT)**.

## Download

Grab the latest build from [Releases](https://github.com/placson07/snipdog/releases/latest):

- **`SnipDog-v1.0.9.zip`** (recommended for sharing — contains `SnipDog.exe` + `README.txt`)
- **`SnipDog.exe`** (direct single-file download)

Works on stock **Windows 10 and Windows 11**. No Python, no runtime installers, and no external DLLs.

## Quick Start

1. Save or unzip `SnipDog.exe` into a normal user folder (`Desktop\SnipDog`, `Documents\SnipDog`, or `Downloads\SnipDog`).
   - Avoid `C:\Program Files` so automatic updates can replace the file without admin rights.
2. Double-click `SnipDog.exe`.
3. If Windows SmartScreen says *"Windows protected your PC"* (unsigned indie app), click **More info → Run anyway** — or inspect the source right here and build it yourself.

## Features

- **Instant paste anywhere:** Every snip auto-copies (Bitmap + lossless PNG) and stays minimized in your taskbar so you can press `Ctrl+V` straight into chat, docs, or AI apps. Click SnipDog on the taskbar anytime to annotate.
- **Region & full-screen capture:** `Alt+Shift+S` (press `Enter` for full screen, `Esc` to cancel).
- **Scrolling capture:** `Alt+Shift+D` auto-scrolls and stitches long pages while keeping sticky headers/footers once and ignoring moving scrollbars.
- **Fast annotation editor:** Select (`V`), Arrow (`A`), Box (`R`), Oval (`O`), Step Badge (`N`), Blur (`B`), Text (`T`), Crop (`C`), `Shift` snapping, S/M/L sizes, 7 colors, and Undo/Redo.
- **Offline Windows OCR (`Ctrl+Shift+O`):** Copy text directly from screenshots using Windows's built-in text recognizer — **zero internet, zero cloud upload, $0**.
- **System / Light / Dark themes:** Follows Windows by default and switches live in Settings without restarting.
- **Customizable shortcuts:** Rebind global and editor shortcuts in **Settings**.
- **Auto-updates:** Checks GitHub Releases automatically and shows an amber banner + red tray icon dot when a new version is out.

## Build From Source

Requires Windows 10/11 with Visual Studio Build Tools (or .NET Framework 4.8 `csc.exe`):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles `dist\SnipDog.exe`, runs all 57 automated tests, and verifies the binary with `--self-test`.

## Privacy & Security

- Zero telemetry, zero analytics, zero cloud uploads.
- All OCR runs locally on your PC via Windows's built-in OCR engine.
- Only network call is checking GitHub Releases for updates (can be turned off in Settings).
- Every release includes a verified SHA-256 checksum.
- See the full [Privacy Policy](PRIVACY.md).

## License & Support

Released under the [MIT License](LICENSE).

If SnipDog saves you time every day, you can [support the project on Ko-fi](https://ko-fi.com/placson07). Completely optional — SnipDog stays 100% free.
