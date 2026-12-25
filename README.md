# 倒计时

一个 Windows 桌面倒计时小工具：单文件、零依赖、始终显示在最前面。

![主界面](docs/screenshot.png)

![到点提醒](docs/screenshot-alarm.png)

## 特点

- **始终置顶**：窗口一直在其它窗口之上。每 2 秒重申一次置顶，被别的置顶窗口压住后会自动回到最前。
- **零依赖**：单个 `倒计时.exe`（约 400 KB），只用 Windows 10/11 自带的运行库，双击即可运行，无需安装。
- **时长倒计时**：时 / 分 / 秒步进输入，最长 99:59:59；或一键选 1 分钟、5 分钟、25 分钟等预设。
- **到点提醒**：面板变红闪烁、播放提示音、任务栏按钮闪烁。提醒约半分钟后自动安静，红色面板保持到点「停止提醒」为止。
- **背景不透明度**：右键菜单 100%–0% 十档。只让面板背景变透明，时间数字和文字始终清晰。
- **迷你模式**：只留时间，双击面板空白处或按 `M` 切换。
- **显示大小**：75%–200% 五档，`Ctrl + 滚轮` 快速调整。
- **自动记忆**：时长、窗口位置和显示偏好保存在 exe 同目录的 `countdown.ini`（绿色便携）；目录不可写时退回 `%LOCALAPPDATA%\CountdownTop`。
- **只开一个**：重复双击不会开出第二个窗口，只会把已有的窗口唤到前面。

## 下载

到 [Releases](../../releases) 下载 `countdown-top.exe`，放到任意目录双击运行。它和本地构建的 `倒计时.exe` 是同一个文件。

首次运行时 Windows 可能弹出 SmartScreen 提示（程序没有数字签名），点「更多信息」→「仍要运行」即可。

## 使用

| 操作 | 方式 |
| --- | --- |
| 开始 / 暂停 / 继续 | 空格，或点「开始」 |
| 重置 | `R` |
| 设置时间 | `T` |
| 迷你模式 | `M`，或双击面板空白处 |
| 显示大小 | `Ctrl + 滚轮`，或右键菜单「显示大小」 |
| 背景不透明度 | 右键菜单「背景不透明度」 |
| 置顶开关 / 声音提醒 | 右键菜单，或标题栏「置顶」 |
| 移动窗口 | 按住面板空白处拖动 |
| 关闭 | 右上角 `×`，或右键菜单「退出」 |

## 从源码构建

只需要 Windows 10/11，不用安装任何 SDK——系统自带的 .NET Framework 编译器就够了：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

产物是 `倒计时.exe`。缺少图标时，脚本会先用 `tools\make-icon.ps1` 生成 `assets\icon.ico`。

## 目录结构

```
src\MainWindow.xaml         界面（内嵌为资源）
src\MainWindow.cs           计时、提醒、菜单、置顶等全部逻辑
src\MainWindow.SelfTest.cs  开发用自检，只在 build.ps1 -Test 时编译，不进正式包
src\Program.cs              入口、单实例
src\AppSettings.cs          配置读写
src\ChimePlayer.cs          内存合成提示音
src\NativeMethods.cs        置顶等 Win32 调用
build.ps1                   构建脚本
tools\make-icon.ps1         图标生成脚本
```

## 许可证

[MIT](LICENSE)
