# GKeyboard

A small, keyboard-only companion app for ASUS ROG Strix Scope II keyboards. It is derived from
[G-Helper](../README.md) — the HID protocol knowledge and keyboard layouts come from there — but keeps
only what a keyboard needs: lighting, per-key colors, profiles, key bindings, battery and power settings.

![GKeyboard window](screenshot.png)

## Supported models

- ROG Strix Scope II (ANSI / ISO)
- ROG Strix Scope II RX (ANSI / ISO)
- ROG Strix Scope II 96 Wireless (ANSI / ISO)
- ROG Strix Scope II 96 RX Wireless (ANSI / ISO)
- ROG Strix Scope II 96 Wireless / RX Wireless behind the OMNI receiver (`0x1ACE`)

Other ASUS keyboards are ignored; the app sits in the tray until a supported device appears.

## Features

- Tray app with a single settings window. Its borderless header has a single minimize button that hides the
  window to the tray (so does Alt+F4); the tray icon restores it.
- Lighting modes (static, breathing, color cycle, rainbow, wave, ripple, star, rain, quicksand, …),
  brightness, animation speed, and per-key custom colors painted directly on the keyboard layout.
- Six on-device profiles: switching a profile reads the device state back into the UI.
- Key bindings and combos, including launching applications or opening websites.
- Battery level/charging state, sleep timer, low-battery warning and auto power-off (wireless models).
- Apply settings to the keyboard or save them to onboard memory.
- Per-key colors and bindings are stored per profile under `%LOCALAPPDATA%\GKeyboard\settings.json`;
  writes are debounced and atomic.
- The tray watcher keeps polling while the window is hidden, with an adaptive cadence: it retries every
  few seconds while the keyboard is asleep or not ready and drops to one battery/standby check every 20 s
  once a keyboard answers, so a standby wake still replays the stored per-key colors within a few seconds
  without keeping the wireless link busy.
- Optional launch at Windows sign-in; only one instance runs.

Logs (including packet-level detail) are written to `%LOCALAPPDATA%\GKeyboard\log.txt`.

## Build and test

Requires the .NET 10 SDK.

```
dotnet build GKeyboard.sln
dotnet test tests/GKeyboard.Core.Tests/GKeyboard.Core.Tests.csproj
```

Builds and tests use `x64` output paths. The app is Windows-only and x64-only. Running the app opens
the settings window; pass `--minimized` to start hidden in the tray (that is what the launch-at-sign-in
entry uses).

## Publish

```
dotnet publish src/GKeyboard.App/GKeyboard.App.csproj -c Release --runtime win-x64 -p:PublishSingleFile=true --no-self-contained
```

The executable is produced in `src/GKeyboard.App/bin/x64/Release/net10.0-windows/win-x64/publish/GKeyboard.exe`.

## Diagnostics

```
GKeyboard.exe --diag
```

`--diag` runs headless: it detects the keyboard, connects, prints battery/profile state, applies a static
effect and direct per-key colors, saves, then exits. Results go to the log file, which makes it easy to
check a device without opening the UI.

## Layout

- `src/GKeyboard.Core` — protocol builders/parsers, layouts, model registry, detection, settings,
  HID abstraction and the `KeyboardController` that orchestrates the device.
- `src/GKeyboard.App` — WinForms tray app, settings window, custom key grid, color picker.
- `tests/GKeyboard.Core.Tests` — protocol, layout, settings, detection and controller tests using a fake
  HID transport. No hardware is needed.

To add a model, extend the registry in `src/GKeyboard.Core/KeyboardModel.cs`, add its LED layout in
`Layouts/KeyboardLayouts.cs`, then register it in the detector. Model `Id` values are persisted in
`settings.json`, so never rename an existing one.
