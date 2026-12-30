# Novasnap

[日本語](README.md) | English | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [한국어](README.ko.md)

A screenshot tool for Windows.

It stays in the background. Press `PrtSc` to capture.

## Requirements

- Windows 10 (version 2004) or later, or Windows 11
- 64-bit (x64)
- The `-lite` zip also needs the [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)

## Getting started

1. Extract the whole zip
2. Run `Novasnap.exe`
3. The settings window opens, and the app stays in the notification area

If "Windows protected your PC" appears, choose "More info" → "Run anyway".

## Basics

| Action | Result |
| --- | --- |
| `PrtSc` | Drag an area to save and copy it |
| Hold `PrtSc` | Show the quick panel |
| `Shift+PrtSc` | Save the whole screen at once |
| `Ctrl+PrtSc` | Pin an area on screen (not saved) |
| Tray icon | Left-click: settings, right-click: menu |
| Right-click an image → "Novasnap" | "Edit" or "Pin" |
| Drag and drop an image | Drop it on the settings window or the quick panel |

You can change the keys in Settings → General.

## Features

### Capture

- Rectangle, window, full screen and freeform
- Snap: sticks to boxes on screen, such as windows and buttons
- Optional menu after selecting: Save, Edit, Pin, Copy

Keys while capturing:

| Key | Result |
| --- | --- |
| `1`–`4` | Change capture mode |
| `S` | Turn snapping on or off |
| `P` | Turn pinning on or off |
| `H` | Hide or show the top menu |
| Arrows | Move 1 px |
| `Enter` | Confirm |
| `Esc` / right-click | Cancel |

### Editing

- Pen, highlighter and eraser
- Line, arrow, frame, speech balloon, step number and text
- Pixelate, blur and paint over
- Crop, rotate, flip and resize
- Read text from an image

### Pinned images

Keep a captured image on screen.

- Drag: move
- Wheel: zoom
- `Ctrl` + wheel: transparency
- Right-click: menu (sharp pixel scaling and more)
- `Esc`: close

### Notifications

- A notification appears right after a capture
- Open the folder or edit the image from it
- Position, look, sound and buttons can be changed in Settings

### Your own commands

Pass a capture to any program (exe, bat, cmd).

Add it in Settings → Commands.

## Where files are saved

By default, files go to `Pictures\Novasnap`.

```
month\app\Novasnap_date_time.png
```

You can change folders and file names in Settings → Saving.

## When keys do not work

Keys marked "Hide from other apps" do not reach games or the Windows Snipping Tool.

Novasnap cannot receive keys in these cases:

- An app running as administrator is in front (run Novasnap as administrator to fix this)
- Software reads keys directly from the keyboard driver

## Updates

- Check for updates in Settings → General
- Checking at startup is on by default
- "Update and restart" installs the new version
- Only the app name and version are sent to GitHub

## Languages

日本語, English, 简体中文, 繁體中文 and 한국어.

Change the language in Settings → General.

You can also add a language or change the wording.

Put a file at `%AppData%\Novasnap\lang\<language code>.json`.

## Uninstall

1. In Settings → General, turn off auto start and the right-click menu
2. Right-click the tray icon → "Quit"
3. Delete these folders
   - The `Novasnap` folder
   - `%AppData%\Novasnap`
   - `%TEMP%\Novasnap`
   - `%TEMP%\.net\Novasnap` (if present)

Your captured images are kept.

## More

- [For developers](docs/development.md) (Japanese)
- [Credits](CREDITS.md) (Japanese)
- [License](LICENSE) (MIT)
