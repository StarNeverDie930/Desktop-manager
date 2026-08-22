# 架构说明

## 微核原则

Kernel 只保存稳定机制：卡片与布局模型、注册表、插件执行作用域、事件、调度、图标以及持久化接口。具体数据获取和用户功能由插件实现。

```text
Plugin.Abstractions
        ↑
Kernel / Plugin.Runtime / Plugins
        ↑
Platform.Windows
        ↑
App composition root
```

插件只引用 Abstractions。App 是唯一组合根，负责构造 Kernel、Runtime、Windows 平台服务和第一方插件。

## 插件生命周期

状态依次为 `Discovered → Disabled → Activating → Active → Deactivating → Disabled`。验证失败进入 `Incompatible`，运行失败进入 `Faulted`，程序集不能卸载进入 `RestartRequired`。

停用顺序：先移除卡片/命令/任务/订阅，再调用插件 `DeactivateAsync`，最后尝试卸载外部插件的 collectible `AssemblyLoadContext`。功能停用不依赖程序集卸载成功。

## UI 模型

- 普通插件返回 `CardSnapshot` 和标准 `CardElement`。
- App 将元素渲染为统一 WinUI 控件并提供 Fluent 主题。
- 可信 XAML 插件和独立进程自由 UI 均不属于 Demo。

### 悬浮卡片窗口决策

单个大 WinUI 顶层窗口即使根元素设置为 `Transparent`，其 DirectComposition 客户区仍可能表现为黑色/主题色，无法满足“卡片之间直接露出桌面”的目标。后续 UI 宿主采用隐藏控制器窗口，并为每张可见卡片创建独立、紧贴内容尺寸的无边框窗口。卡片之间不存在宿主窗口像素，因此可以真正显示后方桌面或应用。右侧工具按钮也使用独立紧凑浮层。

## 状态与数据

SQLite 保存应用设置、插件设置、启用状态和卡片布局。插件只能使用按插件 ID 隔离的 `IPluginSettings`，不能访问数据库连接。

## 安全

Demo 只信任第一方插件及开发者手动放入 Dev 目录的程序集。`AssemblyLoadContext` 只解决依赖冲突，不提供权限隔离。公开插件前必须使用独立 Plugin Host 和受控 IPC。
