# SnipDog Privacy Policy

**Last updated:** December 30, 2026

SnipDog is built to stay private and run locally on your PC.

## What SnipDog Collects
SnipDog does **not** collect, sell, or transmit to any server:
- Screenshots, annotations, or scrolling captures
- Extracted OCR text
- Personal information, accounts, or passwords
- Usage telemetry, analytics, crash reports, or advertising identifiers

## Local Files & Clipboard
- **Core features run locally:** Region capture, scrolling capture, annotations, and text extraction (OCR) all run on your PC using built-in Windows APIs. SnipDog itself never uploads images or text to any cloud service.
- **Saved images:** Screenshots are saved locally as PNG files in your `Pictures\SnipDog` folder only when you click **Copy + Save** (`Ctrl+S`).
- **Windows clipboard:** SnipDog copies screenshots and OCR text to the standard Windows clipboard so you can paste them anywhere. If you enable **Clipboard History** or **Cloud Clipboard Sync** in Windows Settings, Windows itself controls syncing clipboard items across your devices.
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
