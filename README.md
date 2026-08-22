# WinDesktopManager

WinDesktopManager 是面向 Windows 11 24H2+ 的桌面美化与卡片管理器。应用通过用户自定义快捷键或系统托盘图标呼出，使用 WinUI 3 呈现 Windows 11 原生风格的卡片仪表盘。

## 当前能力

- 微核与版本化插件契约
- 插件发现、激活、停用、故障状态与依赖隔离
- 时间、快捷启动、壁纸三个第一方插件
- 可空全局快捷键与首次启动引导
- 系统托盘入口
- 卡片添加、删除、调整尺寸、拖放及 SQLite 布局持久化
- 单元、集成、插件契约和 Appium UI 测试入口

## 开发环境

- Windows 11 24H2 x64
- .NET SDK 10.0.400+
- Windows App SDK 2.4 Stable
- Developer Mode

```powershell
dotnet restore WinDesktopManager.slnx
dotnet build WinDesktopManager.slnx -c Debug
dotnet test WinDesktopManager.slnx -c Debug --no-build
dotnet run --project src/WinDesktopManager.App/WinDesktopManager.App.csproj
```

Agent 在开始修改前必须阅读 [AGENTS.md](AGENTS.md)。
