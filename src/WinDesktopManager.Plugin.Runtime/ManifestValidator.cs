using System.Text.Json;
using System.Text.RegularExpressions;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Plugin.Runtime;

public sealed partial class ManifestValidator(string hostVersion = "0.1.0", string apiVersion = "0.1")
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly HashSet<string> KnownCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "cards", "commands", "settings", "shortcuts", "wallpaper"
    };

    public async ValueTask<(PluginManifest? Manifest, string? Error)> ReadAsync(
        string manifestPath, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var stream = File.OpenRead(manifestPath);
            var manifest = await JsonSerializer.DeserializeAsync<PluginManifest>(stream, SerializerOptions, cancellationToken);
            if (manifest is null) return (null, "Manifest is empty.");
            var error = Validate(manifest, Path.GetDirectoryName(manifestPath)!);
            return error is null ? (manifest, null) : (null, error);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return (null, exception.Message);
        }
    }

    public string? Validate(PluginManifest manifest, string rootPath, bool builtIn = false)
    {
        if (string.IsNullOrWhiteSpace(manifest.Id) || !PluginIdPattern().IsMatch(manifest.Id))
            return "Plugin id must use reverse-domain characters: letters, digits, dots, hyphens or underscores.";
        if (string.IsNullOrWhiteSpace(manifest.Name)) return "Plugin name is required.";
        if (!Version.TryParse(manifest.Version, out _)) return "Plugin version is invalid.";
        if (!Version.TryParse(manifest.MinHostVersion, out var minimumHost)) return "Minimum host version is invalid.";
        if (!Version.TryParse(hostVersion, out var currentHost) || minimumHost > currentHost)
            return $"Plugin requires host {manifest.MinHostVersion} or later.";
        if (!string.Equals(manifest.ApiVersion, apiVersion, StringComparison.OrdinalIgnoreCase))
            return $"Plugin API {manifest.ApiVersion} is incompatible with host API {apiVersion}.";
        if (manifest.Capabilities.Any(capability => !KnownCapabilities.Contains(capability)))
            return "Plugin declares an unknown capability.";
        if (manifest.Extensions.Count == 0) return "Plugin must declare at least one extension.";
        if (builtIn) return null;

        var root = Path.GetFullPath(rootPath) + Path.DirectorySeparatorChar;
        var entryPath = Path.GetFullPath(Path.Combine(rootPath, manifest.EntryAssembly));
        if (!entryPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return "Entry assembly escapes the plugin directory.";
        if (!File.Exists(entryPath)) return $"Entry assembly '{manifest.EntryAssembly}' does not exist.";
        return null;
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
    private static partial Regex PluginIdPattern();
}
