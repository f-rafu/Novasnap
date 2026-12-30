# 版を配る手順（署名）

## 最初の 1 回だけ: 鍵を作る
1. `dotnet run --project Tools/Signer -- keygen` を実行し、常用と予備のパスフレーズ（8 文字以上）を決める
2. `%USERPROFILE%\\.novasnap\\update-key-spare.pem` を USB などへ移して、PC からは消す
3. 書き換わった `Core/update-keys.txt`（公開鍵だけ）をコミットする。`.pem` はどこにもコミットしない

鍵が無いまま作った版は自動で入れ替えない。最初の版を配る前に済ませる。

## 版を出す
1. `App/Novasnap.csproj` の `Version` を上げる。
   変更点を `Core/ReleaseHistory.cs` の版の一覧と `Core/lang/` の 5 言語の `history.<版>` に足す
2. `publish.ps1` を実行する（最後に常用の鍵のパスフレーズを聞く）
3. GitHub でリリースを下書きで作る。タグは `v<版>`
4. `publish/` の zip 2 つ・`SHA256SUMS.txt`・`update.json`・`update.json.sig` を全部添付してから公開する

アプリは `update.json` の署名を、中に入っている公開鍵で確かめる。署名が無い・合わないリリースは自動で入れない。

## 常用の鍵を失くした・漏れた時
1. 環境変数 `NOVASNAP_KEY_DIR` を新しいフォルダにして `keygen` する
2. 書き換わった `Core/update-keys.txt` に、今の予備の公開鍵の行を足す
3. `publish.ps1 -NoSign` で zip を作り、`NOVASNAP_KEY_DIR` を予備の鍵のある所にして
   `dotnet run --project Tools/Signer -- sign publish <版> --spare`

漏れた鍵は、古い版のアプリでは通り続ける。GitHub のアカウントも確かめる。
