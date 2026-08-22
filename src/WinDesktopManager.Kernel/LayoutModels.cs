using WinDesktopManager.Plugin.Abstractions;

namespace WinDesktopManager.Kernel;

public sealed record CardInstance(
    Guid InstanceId,
    string PluginId,
    string CardId,
    int Column,
    int Row,
    CardSize Size,
    bool IsDormant = false);

public interface ILayoutStore
{
    ValueTask<IReadOnlyList<CardInstance>> LoadAsync(CancellationToken cancellationToken = default);
    ValueTask SaveAsync(IReadOnlyList<CardInstance> cards, CancellationToken cancellationToken = default);
}

public sealed class GridLayoutEngine
{
    public static IReadOnlyList<CardInstance> Normalize(IEnumerable<CardInstance> cards, int columnCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columnCount, 1);
        var occupied = new HashSet<(int Column, int Row)>();
        var result = new List<CardInstance>();

        foreach (var card in cards.OrderBy(card => card.Row).ThenBy(card => card.Column))
        {
            var width = Math.Clamp(card.Size.Columns, 1, columnCount);
            var height = Math.Max(1, card.Size.Rows);
            var column = Math.Clamp(card.Column, 0, columnCount - width);
            var row = Math.Max(0, card.Row);

            while (!CanPlace(column, row, width, height, occupied)) row++;
            Mark(column, row, width, height, occupied);
            result.Add(card with { Column = column, Row = row, Size = new CardSize(width, height) });
        }

        return result;
    }

    private static bool CanPlace(int column, int row, int width, int height, HashSet<(int, int)> occupied)
    {
        for (var x = column; x < column + width; x++)
            for (var y = row; y < row + height; y++)
                if (occupied.Contains((x, y))) return false;
        return true;
    }

    private static void Mark(int column, int row, int width, int height, HashSet<(int, int)> occupied)
    {
        for (var x = column; x < column + width; x++)
            for (var y = row; y < row + height; y++) occupied.Add((x, y));
    }
}
