# SnipDog Privacy Policy

**Last updated:** December 30, 2026

SnipDog is built to stay private and run locally on your PC.

## What SnipDog Collects
SnipDog does **not** collect, sell, or transmit to any server:
- Screenshots, annotations, scrolling captures, or video recordings
- Extracted OCR text
- Personal information, accounts, or passwords
- Usage telemetry, analytics, crash reports, or advertising identifiers

## Local Files & Clipboard
- **Core features run locally:** Region capture, scrolling capture, video recording (no audio), video trimming, annotations, color sampling, and text extraction (OCR) all run on your PC using built-in Windows APIs. SnipDog itself never uploads images, videos, or text to any cloud service.
- **Saved images & videos:** Screenshots (`.png`) are saved only when you click **Copy & Save** (`Ctrl+S`), and video clips (`.mp4`) are saved when you stop a recording or export a trim. By default, files go to `Pictures\SnipDog`, or to your chosen custom folder in **Settings → General**.
- **Windows clipboard:** SnipDog copies screenshots, video file references, color codes, OCR text, and optional share links to the standard Windows clipboard. If you enable **Clipboard History** or **Cloud Clipboard Sync** in Windows Settings, Windows itself controls syncing clipboard items across your devices.
- **Local settings:**
  - **Standalone GitHub edition:** `%APPDATA%\SnipDog\settings.json`
  - **Microsoft Store (MSIX) edition:** Stored inside Windows's local app package container (`%LOCALAPPDATA%\Packages\PaulLacson.SnipDog_*\LocalCache\Roaming\SnipDog\settings.json`).

## Network Access
- **Microsoft Store edition:** Makes **zero automatic network calls**. Updates are handled directly by the Microsoft Store.
- **Standalone GitHub edition:** Optionally checks `https://api.github.com/repos/placson07/snipdog/releases/latest` to notify you when a new version is available. You can turn this off anytime in **Settings**.
- **Optional Support link:** In either edition, clicking **Support SnipDog** in **Settings** opens your default web browser to Ko-fi (`https://ko-fi.com/placson07`).

## Contact
If you have privacy questions or want to inspect the source code:
- Source code & issues: https://github.com/placson07/snipdog/issues
