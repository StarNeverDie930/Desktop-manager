# 自动化测试与证据

## 测试层次

- Unit：布局、注册表和纯业务逻辑。
- Integration：Windows 平台适配和插件运行时。
- PluginContract：Manifest、启停、贡献清理、异常及卸载。
- UI：Appium Windows Driver 驱动 WinUI AutomationId。

```powershell
./scripts/test-unit.ps1
./scripts/test-integration.ps1
./scripts/test-all.ps1
./scripts/test-ui.ps1 -AppId "<AUMID>"
```

UI 测试必须在解锁的交互式 Windows 会话中串行运行。所有可交互 WinUI 控件必须设置稳定 `AutomationId`，不得依赖中文显示文本作为唯一定位器。

## 证据结构

每次完整测试在 `artifacts/test-runs/<Run-ID>` 生成环境、Manifest、TRX、覆盖率、日志和截图。原始产物不提交；阶段退出摘要写入 `docs/test-runs/<Run-ID>.md`，并在 `TEST_HISTORY.md` 建立索引。

失败测试仍必须完成证据收集并返回非零退出码。测试配置不得修改真实用户壁纸或启动外部程序；UI 自动化场景应使用隔离配置和测试替身。

