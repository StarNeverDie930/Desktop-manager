using System.Text.Json;
using Microsoft.Data.Sqlite;
using WinDesktopManager.Kernel;
using WinDesktopManager.Platform.Windows;
using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.App;

public sealed class SqliteStateStore : ILayoutStore
{
    private readonly string _connectionString;

    public SqliteStateStore()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinDesktopManager");
        Directory.CreateDirectory(root);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "state.db") }.ToString();
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS app_settings(key TEXT PRIMARY KEY, value TEXT NULL);
            CREATE TABLE IF NOT EXISTS plugin_settings(plugin_id TEXT NOT NULL, key TEXT NOT NULL, value TEXT NULL, PRIMARY KEY(plugin_id, key));
            CREATE TABLE IF NOT EXISTS plugin_states(plugin_id TEXT PRIMARY KEY, enabled INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS cards(instance_id TEXT PRIMARY KEY, plugin_id TEXT NOT NULL, card_id TEXT NOT NULL,
                column_index INTEGER NOT NULL, row_index INTEGER NOT NULL, width INTEGER NOT NULL, height INTEGER NOT NULL,
                is_dormant INTEGER NOT NULL);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async ValueTask<IReadOnlyList<CardInstance>> LoadAsync(CancellationToken cancellationToken = default)
    {
        var cards = new List<CardInstance>();
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand();
        command.CommandText = "SELECT instance_id, plugin_id, card_id, column_index, row_index, width, height, is_dormant FROM cards";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            cards.Add(new CardInstance(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
                reader.GetInt32(3), reader.GetInt32(4), new CardSize(reader.GetInt32(5), reader.GetInt32(6)), reader.GetBoolean(7)));
        return cards;
    }

    public async ValueTask SaveAsync(IReadOnlyList<CardInstance> cards, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        var clear = connection.CreateCommand();
        clear.Transaction = transaction;
        clear.CommandText = "DELETE FROM cards";
        await clear.ExecuteNonQueryAsync(cancellationToken);
        foreach (var card in cards)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO cards VALUES($id,$plugin,$card,$column,$row,$width,$height,$dormant)";
            command.Parameters.AddWithValue("$id", card.InstanceId.ToString());
            command.Parameters.AddWithValue("$plugin", card.PluginId);
            command.Parameters.AddWithValue("$card", card.CardId);
            command.Parameters.AddWithValue("$column", card.Column);
            command.Parameters.AddWithValue("$row", card.Row);
            command.Parameters.AddWithValue("$width", card.Size.Columns);
            command.Parameters.AddWithValue("$height", card.Size.Rows);
            command.Parameters.AddWithValue("$dormant", card.IsDormant);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask<string?> GetSettingAsync(string key, CancellationToken cancellationToken = default)
        => ReadValueAsync("SELECT value FROM app_settings WHERE key=$key", [("$key", key)], cancellationToken);

    public ValueTask SetSettingAsync(string key, string? value, CancellationToken cancellationToken = default)
        => WriteValueAsync("INSERT INTO app_settings(key,value) VALUES($key,$value) ON CONFLICT(key) DO UPDATE SET value=$value",
            [("$key", key), ("$value", value)], cancellationToken);

    public IPluginSettings ForPlugin(string pluginId) => new PluginSettings(this, pluginId);

    public async ValueTask<bool?> GetPluginEnabledAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        var value = await ReadValueAsync("SELECT enabled FROM plugin_states WHERE plugin_id=$key", [("$key", pluginId)], cancellationToken);
        return value is null ? null : value == "1";
    }

    public ValueTask SetPluginEnabledAsync(string pluginId, bool enabled, CancellationToken cancellationToken = default)
        => WriteValueAsync("INSERT INTO plugin_states(plugin_id,enabled) VALUES($key,$value) ON CONFLICT(plugin_id) DO UPDATE SET enabled=$value",
            [("$key", pluginId), ("$value", enabled ? "1" : "0")], cancellationToken);

    public async ValueTask<HotkeyGesture?> GetHotkeyAsync(CancellationToken cancellationToken = default)
    {
        var value = await GetSettingAsync("hotkey", cancellationToken);
        return value is null ? null : JsonSerializer.Deserialize<HotkeyGesture>(value);
    }

    public ValueTask SetHotkeyAsync(HotkeyGesture? gesture, CancellationToken cancellationToken = default)
        => SetSettingAsync("hotkey", gesture is null ? null : JsonSerializer.Serialize(gesture), cancellationToken);

    private async ValueTask<string?> ReadValueAsync(string sql, (string, object?)[] parameters, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand(); command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull
            ? null
            : Convert.ToString(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    private async ValueTask WriteValueAsync(string sql, (string, object?)[] parameters, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var command = connection.CreateCommand(); command.CommandText = sql;
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Item1, parameter.Item2 ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed class PluginSettings(SqliteStateStore owner, string pluginId) : IPluginSettings
    {
        public ValueTask<string?> GetAsync(string key, CancellationToken cancellationToken = default)
            => owner.ReadValueAsync("SELECT value FROM plugin_settings WHERE plugin_id=$plugin AND key=$key",
                [("$plugin", pluginId), ("$key", key)], cancellationToken);
        public ValueTask SetAsync(string key, string? value, CancellationToken cancellationToken = default)
            => owner.WriteValueAsync("INSERT INTO plugin_settings(plugin_id,key,value) VALUES($plugin,$key,$value) ON CONFLICT(plugin_id,key) DO UPDATE SET value=$value",
                [("$plugin", pluginId), ("$key", key), ("$value", value)], cancellationToken);
    }
}
