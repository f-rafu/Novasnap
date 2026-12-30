Novasnap - Windows のスクリーンショットツール
(English follows the Japanese text)

■ 動作環境
  Windows 10 (バージョン 2004) 以降 / Windows 11、64 ビット (x64)
  名前に -lite が付く zip は .NET 8 Desktop Runtime (x64) が必要:
  https://dotnet.microsoft.com/download/dotnet/8.0

■ 使い始め
  1. ダウンロードした zip を右クリック →「プロパティ」→「許可する」があれば
     チェックして OK →「すべて展開」
  2. Novasnap フォルダを置きたい場所へ移す
  3. Novasnap.exe を実行する。設定画面が開き、通知領域に常駐する
  コード署名が無いため「Windows によって PC が保護されました」と出ることがある。
  その時は「詳細情報」→「実行」。

■ 更新
  設定の「一般」の一番上で版の確認と更新ができる。

■ 基本の操作
  PrtSc           画面を止めて、囲んだ範囲を保存・コピー
  Shift+PrtSc     全画面をすぐ保存
  Ctrl+PrtSc      囲んだ範囲を画面に貼る (参考表示。保存しない)
  通知領域        左クリックで設定、右クリックでメニュー
  画像を右クリック「Novasnap」→「編集」「参考表示」
  設定画面に画像をドロップ → 「編集」か「参考表示」を選んで開く
  キーは設定の「ショートカット」で変えられる。
  撮った画像の保存先は、既定では「ピクチャ\Novasnap」。
  管理者として動いているアプリが手前にある間は、キーを受け取れない。

■ このアプリが PC に行うこと
  ・ショートカットのためにキーボードのフックを使う (入力は記録しない)
  ・通信はしない (ボタンを押してブラウザでサイトを開く時を除く)
  ・画像の右クリックメニューを登録する (今のユーザーだけ。既定でオン)
  ・自動起動は、設定でオンにした時だけ登録する
  ・撮影画面を出している間、重なる Windows の通知を画面の外へ一時的に移す
  ・設定とエラーの記録は %AppData%\Novasnap に置く

■ アンインストール
  1. 設定の「一般」で「パソコンの起動時に自動で始める」と
     「画像の右クリックメニューに…」をオフにする
  2. 通知領域のアイコンを右クリック →「終了」
  3. 次を削除する: Novasnap フォルダ、%AppData%\Novasnap、%TEMP%\Novasnap、
     %TEMP%\.net\Novasnap (ある場合)
  撮った画像は残る。

■ 更新
  通知領域から終了して、Novasnap.exe を新しいものに置き換える。設定は残る。

■ ライセンス
  MIT License (LICENSE.txt)。同梱する部品は THIRD-PARTY-NOTICES.txt。
  無保証。使用は自己責任で。


------------------------------------------------------------------------

Novasnap - a screenshot tool for Windows

* Requirements
  Windows 10 (version 2004) or later / Windows 11, 64-bit (x64)
  The "-lite" zip also needs the .NET 8 Desktop Runtime (x64):
  https://dotnet.microsoft.com/download/dotnet/8.0

* Getting started
  1. Right-click the downloaded zip > Properties > check "Unblock" if shown,
     then "Extract All".
  2. Move the Novasnap folder wherever you like.
  3. Run Novasnap.exe. The settings window opens and the app stays in the
     notification area.
  The app is not code-signed, so "Windows protected your PC" may appear.
  Choose "More info" > "Run anyway".

* Basics
  PrtSc          Freeze the screen, drag a region to save and copy it
  Shift+PrtSc    Save the whole screen at once
  Ctrl+PrtSc     Pin a region on screen (nothing is saved)
  Tray icon      Left-click: settings, right-click: menu
  Right-click an image > "Novasnap" > "Edit" / "Pin"
  Drop an image on the settings window, then choose "Edit" or "Pin"
  Keys can be changed on the shortcut settings page.
  Captures are saved to "Pictures\Novasnap" by default.
  Hotkeys do not work while an app running as administrator is in front.

* What the app does on your PC
  - Uses a keyboard hook for its shortcuts (keystrokes are not recorded)
  - No network communication (except opening a web page in your browser when
    you press a button for it)
  - Adds a right-click menu for image files (current user only, on by default)
  - Starts with Windows only if you turn that on in the settings
  - While the capture screen is open, temporarily moves overlapping Windows
    notifications off screen
  - Keeps settings and the error log in %AppData%\Novasnap

* Uninstall
  1. In Settings > General, turn off "Start when the computer starts" and the
     image right-click menu.
  2. Right-click the tray icon > "Quit".
  3. Delete the Novasnap folder, %AppData%\Novasnap, %TEMP%\Novasnap and
     %TEMP%\.net\Novasnap (if present).
  Your captured images are kept.

* Update
  Quit from the tray and replace Novasnap.exe. Settings are kept.

* License
  MIT License (LICENSE.txt). Bundled components: THIRD-PARTY-NOTICES.txt.
  Provided without warranty.
