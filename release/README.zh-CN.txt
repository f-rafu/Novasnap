Novasnap - Windows 截图工具


■ 运行环境
  Windows 10 (版本 2004) 及以上 / Windows 11
  64 位 (x64)

  名称带 -lite 的 zip 还需要 .NET 8 Desktop Runtime (x64)。
  https://dotnet.microsoft.com/download/dotnet/8.0


■ 开始使用
  1. 右键 zip →“属性”
     如果有“解除锁定”，勾选后点确定
  2. “全部解压缩”
  3. 运行 Novasnap.exe

  打开设置窗口，程序常驻通知区域。

  如果出现“Windows 已保护你的电脑”，
  请点击“更多信息”→“仍要运行”。


■ 基本操作
  PrtSc         框选范围，保存并复制
  Shift+PrtSc   立即保存全屏
  Ctrl+PrtSc    把选区贴在屏幕上 (不保存)
  通知区域图标  左键打开设置，右键打开菜单
  右键图片 →“Novasnap”  编辑 / 参考显示

  快捷键可在“设置”→“常规”中修改。
  默认保存在“图片\Novasnap”。


■ 本应用在电脑上做的事
  ・为快捷键使用键盘钩子 (不记录输入内容)
  ・只在检查和下载更新时连接 GitHub
    (只发送应用名称和版本号；启动时检查可在设置中关闭)
  ・注册图片的右键菜单 (仅当前用户，默认开启)
  ・只有在设置中开启时，才注册开机启动
  ・截图时，暂时把遮挡的 Windows 通知移到屏幕外
  ・设置和错误记录保存在 %AppData%\Novasnap


■ 更新
  在“设置”→“常规”中检查和更新。


■ 卸载
  1. 在“设置”→“常规”中关闭自动启动和右键菜单
  2. 右键通知区域图标 →“退出”
  3. 删除以下文件夹
     ・Novasnap 文件夹
     ・%AppData%\Novasnap
     ・%TEMP%\Novasnap
     ・%TEMP%\.net\Novasnap (如果有)

  已截的图片会保留。


■ 许可证
  MIT License (LICENSE.txt)
  附带组件请见 THIRD-PARTY-NOTICES.txt。
  不提供任何担保，使用风险自负。
