<h1 align="center">DeskDock</h1>

<p align="center">
  给 Windows 换一套底部程序坞 + 启动台：收起系统任务栏，常用程序、正在运行的窗口、时间网络音量都放进一条程序坞里。<br>
  A dock and launchpad for Windows 10/11, written as a single C# file with no dependencies.
</p>

<p align="center">
  <a href="https://github.com/liuyede447/DeskDock/releases"><img src="https://img.shields.io/github/v/release/liuyede447/DeskDock?style=flat-square" alt="release"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078d4?style=flat-square" alt="platform">
  <img src="https://img.shields.io/badge/C%23-WinForms%20%C2%B7%20.NET%20Framework%204-512bd4?style=flat-square" alt="C# WinForms">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green?style=flat-square" alt="MIT"></a>
</p>

## 功能

| 模块 | 能做什么 |
| --- | --- |
| **程序坞** | 固定常用程序；正在运行的程序也会出现在程序坞上，悬停显示窗口预览，可切换、新建或关闭窗口；拖动排序，拖出即移除 |
| **启动台** | 点九宫格打开，列出全部软件、文件夹和文档；新装的程序、新建的文件会自动出现；拖到程序坞即固定 |
| **搜索** | 启动台里直接打字，支持中文、英文和拼音首字母（例如 `rwglq` 找到任务管理器） |
| **系统命令** | 内置 40 多个常用入口：设置、控制面板、任务管理器、设备管理器、环境变量、注册表、关机 / 重启 / 睡眠 / 锁屏（关机、重启前会先确认） |
| **状态区** | 程序坞右侧显示输入法、网络、音量（滚轮调节）、电池和时间，点击打开对应的系统面板 |
| **系统任务栏** | 可完全隐藏，需要时按 `Ctrl+Alt+B` 或双击九宫格呼出，再按一次收回；退出时自动还原 |
| **桌面时钟** | 可放在四个角或顶部居中，支持 24 小时制 |
| **其他** | 隐藏桌面图标、开机自启、全局快捷键呼出 / 收起程序坞、按时段换问候语 |

程序坞有三种显示方式：始终显示（预留屏幕底部）、窗口挡住时自动隐藏（默认）、完全隐藏只靠快捷键呼出。所有设置都在程序坞的右键菜单里。

## 安装

**方式一：下载 exe**

1. 从 [Releases](https://github.com/liuyede447/DeskDock/releases) 下载 `DeskDock.exe`。
2. 放到任意目录（推荐 `%LOCALAPPDATA%\DeskDock`），双击运行。
3. 想开机自启，在程序坞右键菜单里勾选“开机自动启动”。

Windows 10 / 11 自带 .NET Framework 4.x，不需要再装运行库。exe 没有签名，第一次运行时 SmartScreen 可能会提示，点“更多信息 → 仍要运行”。

**方式二：自己编译**

只需要系统自带的 C# 编译器，不用装 Visual Studio：

```powershell
git clone https://github.com/liuyede447/DeskDock.git
cd DeskDock
powershell -ExecutionPolicy Bypass -File build.ps1            # 生成 bin\DeskDock.exe
powershell -ExecutionPolicy Bypass -File build.ps1 -Install   # 同时装到 %LOCALAPPDATA%\DeskDock
```

## 使用

| 操作 | 效果 |
| --- | --- |
| 单击程序坞图标 | 打开程序；已运行时切换到它的窗口 |
| 悬停正在运行的程序 | 显示窗口预览 |
| 单击九宫格 | 打开 / 关闭启动台 |
| 双击九宫格 / `Ctrl+Alt+B` | 呼出或收起系统任务栏 |
| 右键程序坞 | 显示方式、快捷键、时钟、状态区、开机自启、退出等全部设置 |
| 全局快捷键 | 默认 ``Ctrl+Alt+` ``，可在右键菜单换成 `Ctrl+Alt+Q`、`Alt+Shift+D` 等 7 种之一 |

命令行参数：

| 参数 | 作用 |
| --- | --- |
| `--restore-taskbar` | 还原系统任务栏（程序被强制结束后用） |
| `--autostart-on` / `--autostart-off` | 打开或关闭开机自启 |
| `--shot <目录>` | 自检截图，把程序坞和启动台各状态截到指定目录 |

## 数据与卸载

设置和固定的程序都保存在 `%LOCALAPPDATA%\DeskDock`：`settings.txt`（设置）、`pins.txt`（固定的程序）、`order.txt`（排序）、`iconcache\`（图标缓存）。不联网，也不上传任何数据。

卸载：在右键菜单里取消开机自启，点“退出程序坞”（系统任务栏会自动还原），再删除上面的目录。万一任务栏没有回来，运行一次 `DeskDock.exe --restore-taskbar`。

## 开发

全部代码在 [DeskDock.cs](DeskDock.cs) 一个文件里，约 5400 行，主要的类：

| 类 | 负责 |
| --- | --- |
| `DockForm` | 程序坞本体：布局、动画帧循环、拖放、右键菜单、快捷键、状态区 |
| `LaunchpadForm` | 启动台：全部软件网格、搜索、拼音匹配 |
| `PreviewForm` | 运行中窗口的预览 |
| `ClockForm` | 桌面时钟 |
| `Catalog` | 系统命令目录（设置页、管理工具、电源操作） |
| `Native` | Win32 / Shell 调用：任务栏隐藏与还原、图标提取、开机自启、窗口枚举 |

git 历史里保留了从 v1 到 v18 的每个版本。

## 许可

[MIT](LICENSE)
