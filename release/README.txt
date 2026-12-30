Novasnap - Windows のスクリーンショットツール

English: README.en.txt
简体中文: README.zh-CN.txt
繁體中文: README.zh-TW.txt
한국어: README.ko.txt


■ 動作環境
  Windows 10 (バージョン 2004) 以降 / Windows 11
  64 ビット (x64)

  名前に -lite が付く zip は .NET 8 Desktop Runtime (x64) も必要です。
  https://dotnet.microsoft.com/download/dotnet/8.0


■ 始め方
  1. zip を右クリック →「プロパティ」
     「許可する」があれば、チェックして OK
  2. 「すべて展開」
  3. Novasnap.exe を実行する

  設定画面が開き、通知領域に常駐します。

  「Windows によって PC が保護されました」と出たら、
  「詳細情報」→「実行」を押してください。


■ 基本の操作
  PrtSc         範囲を囲んで、保存・コピー
  Shift+PrtSc   全画面をすぐ保存
  Ctrl+PrtSc    範囲を画面に貼る (保存しない)
  通知領域      左クリックで設定、右クリックでメニュー
  画像を右クリック →「Novasnap」  編集・参考表示

  キーは設定の「一般」で変えられます。
  保存先は、最初は「ピクチャ\Novasnap」です。


■ このアプリが PC に行うこと
  ・ショートカットのためにキーボードのフックを使う (入力は記録しない)
  ・更新の確認と更新のときだけ GitHub に接続する
    (送るのはアプリ名と版だけ。起動時の確認は設定でオフにできる)
  ・画像の右クリックメニューを登録する (今のユーザーだけ。最初はオン)
  ・自動起動は、設定でオンにしたときだけ登録する
  ・撮影中は、重なる Windows の通知を一時的に画面の外へ移す
  ・設定とエラーの記録を %AppData%\Novasnap に置く


■ 更新
  設定の「一般」で、確認と更新ができます。


■ アンインストール
  1. 設定の「一般」で、自動起動と右クリックメニューをオフにする
  2. 通知領域のアイコンを右クリック →「終了」
  3. 次のフォルダを削除する
     ・Novasnap フォルダ
     ・%AppData%\Novasnap
     ・%TEMP%\Novasnap
     ・%TEMP%\.net\Novasnap (ある場合)

  撮った画像は残ります。


■ ライセンス
  MIT License (LICENSE.txt)
  同梱する部品は THIRD-PARTY-NOTICES.txt を見てください。
  無保証です。使用は自己責任でお願いします。
