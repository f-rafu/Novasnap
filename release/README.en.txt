Novasnap - a screenshot tool for Windows


* Requirements
  Windows 10 (version 2004) or later / Windows 11
  64-bit (x64)

  The "-lite" zip also needs the .NET 8 Desktop Runtime (x64).
  https://dotnet.microsoft.com/download/dotnet/8.0


* Getting started
  1. Right-click the zip > "Properties"
     If "Unblock" is shown, check it and press OK
  2. "Extract All"
  3. Run Novasnap.exe

  The settings window opens, and the app stays in the notification area.

  If "Windows protected your PC" appears,
  choose "More info" > "Run anyway".


* Basics
  PrtSc         Drag an area to save and copy it
  Shift+PrtSc   Save the whole screen at once
  Ctrl+PrtSc    Pin an area on screen (not saved)
  Tray icon     Left-click: settings, right-click: menu
  Right-click an image > "Novasnap"   Edit / Pin

  You can change the keys in Settings > General.
  Files are saved to "Pictures\Novasnap" by default.


* What the app does on your PC
  - Uses a keyboard hook for shortcuts (keystrokes are not recorded)
  - Connects to GitHub only to check for and download updates
    (sends only the app name and version;
     the check at startup can be turned off in Settings)
  - Adds a right-click menu for images (current user only, on by default)
  - Starts with Windows only if you turn that on
  - While capturing, temporarily moves overlapping Windows notifications
    off screen
  - Keeps settings and the error log in %AppData%\Novasnap


* Update
  Check and update in Settings > General.


* Uninstall
  1. In Settings > General, turn off auto start and the right-click menu
  2. Right-click the tray icon > "Quit"
  3. Delete these folders
     - The Novasnap folder
     - %AppData%\Novasnap
     - %TEMP%\Novasnap
     - %TEMP%\.net\Novasnap (if present)

  Your captured images are kept.


* License
  MIT License (LICENSE.txt)
  Bundled components: see THIRD-PARTY-NOTICES.txt.
  Provided without warranty. Use at your own risk.
