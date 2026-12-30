# 開発者向けの説明

[README に戻る](../README.md)

C# / .NET 8 / WPF で作っています。

コマンドは、リポジトリの一番上のフォルダで実行します。

## ビルドと起動

```powershell
dotnet build App/Novasnap.csproj -c Release -nologo -v minimal
```

```powershell
App/bin/Release/net8.0-windows10.0.19041.0/Novasnap.exe
```

## テスト

```powershell
dotnet test Tests/Novasnap.Tests.csproj
```

## 配布用の zip を作る

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File publish.ps1
```

`publish/` に次の 5 つができます。

- .NET 同梱版の zip
- 軽量版（`-lite`）の zip
- `SHA256SUMS.txt`
- `update.json`（アプリが更新を確かめる一覧）
- `update.json.sig`（その署名）

最後に署名の鍵のパスフレーズを聞きます。手元で試すだけなら `publish.ps1 -NoSign` で署名を省けます。

版の番号は `App/Novasnap.csproj` の `Version` です。

zip に入れる説明とライセンス表記は `release/` にあります。

## 新しい版の出し方

鍵の作り方と、版を出す手順は [release.md](release.md) にあります。

注意:

- アプリは一番新しいリリースを見る。下書きとプレリリースは対象外
- `update.json` の署名が無い・合わないリリースは、自動で入れない
- zip の中の exe の版がタグより古いと、入れ替えを止める
- リポジトリが非公開の間は「まだ公開されていません」と出る
- 配布の zip から使っている時だけ入れ替える。自分でビルドしたものや、管理者で動かしている時は、ダウンロードページを開くだけ

## フォルダの中身

| 場所 | 内容 |
| --- | --- |
| `Core/` | 画面に依存しない処理（設定・保存先・判定・計算）。テストの対象 |
| `App/Sys/` | 画面の取得・キー・撮影の流れ・コマンド・通知の音・通知領域 |
| `App/UI/` | 上部メニュー・簡易パネル・通知・参考表示・編集・設定 |
| `Tools/Signer/` | 更新の署名の鍵を作り、配布物に署名する道具（配布しない） |
| `Shared/Sdc/` | テーマ・画面の部品・文字認識（作者の ScreenDataCalc から写したもの） |
| `Shared/At/` | 自動起動・アイコン（作者の AnyTranslate から写したもの） |

設定は `%AppData%\Novasnap\settings.json` に保存します。

エラーは同じ場所の `error.log` に記録します。

言語ファイルは `Core/lang/*.json` です。

## 見た目の確認

画面を画像に書き出して確認できます。

```powershell
$env:NOVASNAP_ROOT="$env:TEMP\ns_snap"; Novasnap.exe --snapshot out.png --view settings-general
```

`--view` に指定できる名前:

| 名前 | 内容 |
| --- | --- |
| `settings-<general\|keys\|capture\|quick\|save\|command\|toast\|pin\|look\|history>` | 設定の各ページ |
| `settings-drop` | 設定画面に画像を重ねた所 |
| `quick` / `quick-drag` | 簡易パネル / 画像を重ねた所 |
| `overlay-<rect\|window\|full\|free\|snap\|pin>` | 撮影画面 |
| `overlay-menu` / `overlay-menu-<window\|full\|free>` | 囲んだ後のメニュー |
| `toast` / `toast-custom` | 通知 / 大きい画像とボタン多め |
| `editor` / `editor-text` / `editor-color` / `editor-shapes` | 編集画面 |
| `editor-resize` / `editor-angle` | 大きさ・角度を指定する窓 |
| `pin` / `pin-hover` / `pin-hover-white` / `pin-menu` | 参考表示の窓 |
| `pin-turn` / `pin-turn-menu` | 回転・反転中の参考表示 |
| `drop` | 落とした後の選択の窓 |

ほかの指定:

| 指定 | 内容 |
| --- | --- |
| `--file <画像>` | `pin` で使うファイル |
| `--lang en` | 言語 |
| `--light` | ホワイトのテーマ |
| `--nav top` | 設定のタブを上にする |
| `--bar bottom` | 上部メニューを下にする |
| `--end` | 設定画面を一番下まで送る |
| `--width 600` | 窓の幅 |

## コマンドライン

```powershell
Novasnap.exe --edit <画像>
```

```powershell
Novasnap.exe --pin <画像>
```
