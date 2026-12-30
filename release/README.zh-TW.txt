Novasnap - Windows 螢幕擷取工具


■ 系統需求
  Windows 10 (版本 2004) 以上 / Windows 11
  64 位元 (x64)

  名稱帶 -lite 的 zip 還需要 .NET 8 Desktop Runtime (x64)。
  https://dotnet.microsoft.com/download/dotnet/8.0


■ 開始使用
  1. 右鍵 zip →「內容」
     如果有「解除封鎖」，勾選後按確定
  2. 「解壓縮全部」
  3. 執行 Novasnap.exe

  開啟設定視窗，程式常駐在通知區域。

  如果出現「Windows 已保護您的電腦」，
  請按「其他資訊」→「仍要執行」。


■ 基本操作
  PrtSc         框選範圍，儲存並複製
  Shift+PrtSc   立即儲存全螢幕
  Ctrl+PrtSc    把選取範圍貼在螢幕上 (不儲存)
  通知區域圖示  左鍵開啟設定，右鍵開啟選單
  右鍵圖片 →「Novasnap」  編輯 / 參考顯示

  快捷鍵可在「設定」→「一般」中修改。
  預設儲存在「圖片\Novasnap」。


■ 本程式在電腦上做的事
  ・為快捷鍵使用鍵盤掛鉤 (不記錄輸入內容)
  ・只在檢查和下載更新時連線到 GitHub
    (只傳送應用程式名稱和版本號；啟動時檢查可在設定中關閉)
  ・登錄圖片的右鍵選單 (僅目前使用者，預設開啟)
  ・只有在設定中開啟時，才登錄開機啟動
  ・擷取時，暫時把遮擋的 Windows 通知移到螢幕外
  ・設定和錯誤紀錄存放在 %AppData%\Novasnap


■ 更新
  在「設定」→「一般」中檢查和更新。


■ 解除安裝
  1. 在「設定」→「一般」中關閉自動啟動和右鍵選單
  2. 右鍵通知區域圖示 →「結束」
  3. 刪除以下資料夾
     ・Novasnap 資料夾
     ・%AppData%\Novasnap
     ・%TEMP%\Novasnap
     ・%TEMP%\.net\Novasnap (如果有)

  已擷取的圖片會保留。


■ 授權
  MIT License (LICENSE.txt)
  附帶元件請見 THIRD-PARTY-NOTICES.txt。
  不提供任何擔保，使用風險自負。
