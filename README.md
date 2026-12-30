# SnipDog

A lightweight, single-file Windows screenshot, annotation, scrolling capture, video clip, and offline text-copy tool — **~238 KB**, launches in **~0.1s**, zero installer, zero admin rights, and **100% free & open source (MIT)**.

## Download (1 Click — No GitHub Browsing Needed)

- **Direct download (recommended):** [**Download `SnipDog.zip`**](https://github.com/placson07/snipdog/releases/latest/download/SnipDog.zip) *(always grabs the latest version — contains `SnipDog.exe` + `README.txt`)*
- **Versioned release & checksums:** [SnipDog v1.0.12](https://github.com/placson07/snipdog/releases/latest) (`SnipDog-v1.0.12.zip` or `SnipDog.exe`)
- **Microsoft Store & WinGet:** Submissions pending approval. Direct download above works right now on stock **Windows 10 and Windows 11**.

## Quick Start

1. Unzip `SnipDog.exe` into a normal user folder (`Desktop\SnipDog`, `Documents\SnipDog`, or `Downloads\SnipDog`).
   - Avoid `C:\Program Files` so automatic updates can replace the file without admin rights.
2. Double-click `SnipDog.exe`.
3. If Windows SmartScreen shows *"Windows protected your PC"* (unsigned indie build), click **More info → Run anyway** — or build it yourself right from source.

## Features

- **Instant paste anywhere:** Every snip auto-copies (Bitmap + lossless PNG) and minimizes to your taskbar so you can press `Ctrl+V` straight into chat, docs, or AI apps. Click SnipDog on the taskbar anytime to annotate.
- **Region & full-screen capture (`Alt+Shift+S`):** Press `Enter` for full screen, `Esc` to cancel.
- **Scrolling capture (`Alt+Shift+W`):** Drag the scrollable pane, click **Start**, scroll at your own pace, and click **Stop** (or `Esc`). Keeps sticky headers/footers once and ignores moving scrollbars.
- **Record & trim video clips (`Alt+Shift+R`, no audio):** Built-in Windows H.264 MP4 recording with **Start / Pause / Stop / Discard** and a built-in **Preview & Trim** window (play, loop, scrub, trim, copy file, open folder, save as, discard).
- **Clean annotation editor:** `Select` (`V`), `Arrow` (`A`), `Box` (`R`), `Oval` (`O`), `Text` (`T`), `Step` (`N`), `Highlight` (`H`, with contextual **Opacity %** from `20%` to `100%`), and `Crop…` (`C`), plus matched vector eyedropper next to the color swatches and Undo/Redo.
- **Offline text copy (`Ctrl+Shift+O`):** Grab text directly from screenshots using Windows's built-in OCR — **zero internet, zero cloud upload, $0**.
- **Custom save folder & filename format:** Configure your output folder (default `Pictures\SnipDog`) and filename template (`{date}`, `{time}`, `{yyyy}`, `{MM}`, `{dd}`, `{HH}`, `{mm}`, `{ss}`) in **Settings → General**.
- **System / Light / Dark themes, custom shortcuts, `Share SnipDog` & `Report a bug`:** Copy a ready-to-share download link from **Settings**, and file pre-filled bug reports right from the welcome screen.
- **Auto-updates:** Checks GitHub Releases at startup + daily (can be turned off in Settings; manual **Check Now** always works).

## Build From Source

Requires Windows 10/11 with Visual Studio Build Tools (or .NET Framework 4.8 `csc.exe`):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Compiles `dist\SnipDog.exe`, runs all 82 automated tests, and verifies the binary with `--self-test`.

## Privacy & Security

- Zero telemetry, zero analytics, zero cloud uploads.
- All captures, video clips, trimming, and OCR run locally on your PC using built-in Windows APIs.
- Only automatic network call (standalone edition only) is checking GitHub Releases for updates (can be turned off in Settings).
- Every release includes verified SHA-256 checksums.
- See the full [Privacy Policy](PRIVACY.md).

## License & Support

Released under the [MIT License](LICENSE).

If SnipDog saves you time every day, you can [support the project on Ko-fi](https://ko-fi.com/placson07). Completely optional — SnipDog stays 100% free.
