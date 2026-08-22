# plugin.json 规范（API 0.1）

```json
{
  "id": "com.example.plugin",
  "name": "示例插件",
  "version": "0.1.0",
  "apiVersion": "0.1",
  "entryAssembly": "Example.Plugin.dll",
  "entryType": "Example.Plugin.EntryPlugin",
  "minHostVersion": "0.1.0",
  "capabilities": ["cards"],
  "extensions": ["card"]
}
```

## 字段

- `id`：全局唯一、不可变的插件 ID。
- `version`：可由 `System.Version` 解析的版本。
- `apiVersion`：必须与当前宿主 API `0.1` 一致。
- `entryAssembly`：插件目录内的入口程序集，不允许路径逃逸。
- `entryType`：公开、可实例化并实现 `IPlugin` 的完整类型名。
- `minHostVersion`：最低宿主版本。
- `capabilities`：`cards`、`commands`、`settings`、`shortcuts`、`wallpaper`。
- `extensions`：当前支持 `card`。

Manifest 在加载 DLL 之前验证。重复 ID、未知能力、路径逃逸、缺失程序集和版本不兼容均进入 `Incompatible`。

