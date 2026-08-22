# HelloCardPlugin

这是最小的标准卡片插件示例，只引用 `WinDesktopManager.Plugin.Abstractions`。

```powershell
dotnet publish -c Debug -r win-x64
```

将发布目录复制到：

```text
%LOCALAPPDATA%\WinDesktopManager\Plugins\Dev\com.example.hello\0.1.0\
```

重启 Demo 后，可在插件管理页发现并启用它。

