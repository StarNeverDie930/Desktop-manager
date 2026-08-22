# 插件开发指南（API 0.1）

## 最小步骤

1. 创建目标为 `net10.0-windows10.0.26100.0` 的类库。
2. 只引用 `WinDesktopManager.Plugin.Abstractions`。
3. 设置 `<EnableDynamicLoading>true</EnableDynamicLoading>`。
4. 对 Abstractions 引用设置 `Private=false` 和 `ExcludeAssets=runtime`。
5. 实现 `IPlugin`；卡片插件同时实现 `ICardProvider`。
6. 添加 `plugin.json` 并复制到输出目录。
7. 将发布输出复制到 `%LOCALAPPDATA%\WinDesktopManager\Plugins\Dev\<Id>\<Version>`。

完整示例位于 `samples/HelloCardPlugin`。

## 规则

- 插件 ID 使用反向域名形式且升级后不可改变。
- 激活时注册贡献；不保存宿主注册表的内部对象。
- 所有后台任务必须通过 `IPluginScheduler` 创建。
- 所有事件订阅必须通过 `IPluginEventBus` 创建。
- 响应取消令牌，不创建无法停止的线程。
- 不引用 WinUI、宿主窗口、Kernel 或数据库。
- 不在静态字段中保存宿主对象。

## 标准卡片

通过 `CardDescriptor` 声明尺寸、模板和刷新周期，通过 `CardSnapshot` 返回文本、图片、按钮、进度、键值及容器元素。动作由 `HandleActionAsync` 处理。

## 停用语义

宿主会先撤销注册贡献，再调用 `DeactivateAsync`。插件应在五秒内完成清理。若遗留线程或静态引用阻止卸载，宿主会标记 `RestartRequired`。

