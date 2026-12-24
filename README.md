# Novasnap
スクリーンショットのツール。常駐して PrtSc で撮る。C# / .NET 8 / WPF。

## ビルドと起動
```powershell
dotnet build Novasnap/App/Novasnap.csproj -c Release -nologo -v minimal
```
```powershell
Novasnap/App/bin/Release/net8.0-windows10.0.19041.0/Novasnap.exe
```
配布用の 1 つの exe:
```powershell
dotnet publish Novasnap/App/Novasnap.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```
テスト: `dotnet test Novasnap/Tests/Novasnap.Tests.csproj`

## 使い方
| 操作 | 内容 |
| --- | --- |
| `PrtSc` | その時点の画面を止めて、上に簡易パネル。囲むと保存してコピーする |
| `Shift+PrtSc` | 全画面をすぐ保存 |
| `Ctrl+PrtSc` | 囲んだ範囲を参考表示（保存せず画面に貼る） |
| 通知領域のアイコン | 左クリックで設定、右クリックでメニュー |

キーは設定の「ショートカット」で変えられる（使っている窓をすぐ撮るキーも割り当てられる）。

### 簡易パネル
四角形 / ウィンドウ / 全画面 / フリーフォーム、3・5・10 秒の遅延、参考表示の切り替え。
`1`〜`4` 撮り方、`P` 参考表示、矢印で 1px、`Enter` で決定、`Esc` / 右クリックで中止。

### 効果音
画像が撮れた時に 1 回鳴る（中止・失敗では鳴らない）。設定の「撮影」で、シャッター（既定）/ クリック / ポップ / ビープ / 鈴 / 自分の音声ファイル（wav・mp3・m4a・wma）/ 鳴らさない、と音量を選ぶ。
内蔵の音はその場で波形を作る。自分のファイルが無い・開けない時はシャッター音になる。

### 通知
保存すると自前の通知を出し、数秒で下がる。ボタンは「閉じる」「フォルダを開く」「編集」。

### 編集
ペン・蛍光ペン・消しゴム・直線・矢印・枠線・丸枠・塗りつぶし・テキスト・切り抜き・文字の読み取り。
保存は、撮った画像と同じ名前を入れた保存の画面を出す。

### 参考表示の窓
ドラッグで移動、ホイールで拡大縮小、`Ctrl`+ホイールで透け具合、`Esc` で閉じる、右クリックでメニュー（不透明度・常に手前に出す など）。

## 保存先
既定は `C:\Users\<ユーザー名>\Pictures\Novasnap`。
既定の分け方は `年月\アプリ\Novasnap_日付_時刻.png`。全画面と、アプリが決まらない範囲は `Main`。
範囲を囲んだ時は、範囲の 6 割以上を占める窓のアプリになる。

ファイル名で使える記号（設定の「保存」の表の行を押すと、欄のカーソルの位置に入る）:

| 記号 | 意味 | 例 |
| --- | --- | --- |
| `{date}` | 日付 | `20261224` |
| `{time}` | 時刻 | `101500` |
| `{yyyy}` `{MM}` `{dd}` | 年・月・日 | `2026` `12` `24` |
| `{HH}` `{mm}` `{ss}` | 時（24 時間）・分・秒 | `10` `15` `00` |
| `{app}` | アプリの名前。全画面や、アプリが決まらない時はメインのフォルダ名 | `chrome` |

ファイル名に使えない文字は置き換わる。同じ名前があると `(2)` `(3)` が付く。

## PrtSc を奪う
キーは低レベルフックで受ける。「ほかのアプリに渡さない」をオンにしたキーは、ゲーム（Roblox など）や Windows の切り取りツールに届かない。

制限:
- 管理者として動いているアプリが手前にある間は、キーを受け取れない（Novasnap も管理者で動かせば受け取れる）
- キーボードドライバから直接読むソフトには効かない

## 言語
日本語 / English / 简体中文 / 繁體中文 / 한국어。
`%AppData%\Novasnap\lang\<言語コード>.json` を置くと言語を足せる・文字を直せる（形は `Core/lang/ja.json`。直すキーだけでよい）。

## 中身
| 場所 | 内容 |
| --- | --- |
| `Core/` | 設定・保存先の決め方・アプリの判定・キーの判定・言語（画面に依存しない。テストの対象） |
| `App/Sys/` | 画面の取得・キーのフック・撮影の流れ・効果音・画像の保存とコピー・通知領域 |
| `App/UI/` | 簡易パネル・通知・参考表示・編集・設定 |

テーマ・画面の部品・文字認識は `ScreenDataCalc/`、自動起動・アイコンの扱いは `AnyTranslate/App/` のファイルをそのまま使う。
設定は `%AppData%\Novasnap\settings.json`、エラーは同じ場所の `error.log`。

## 見た目の確認
```powershell
$env:NOVASNAP_ROOT="$env:TEMP\ns_snap"; Novasnap.exe --snapshot out.png --view settings-general
```
`--view` は `settings-<general|keys|capture|save|toast|pin|look>` / `overlay-<rect|window|full|free>` / `toast` / `editor` / `pin` / `pin-menu`（参考表示の右クリックメニュー）。
ほかに `--lang en` `--light` `--nav top` `--bar bottom` `--end`（設定画面を一番下まで送る）。
