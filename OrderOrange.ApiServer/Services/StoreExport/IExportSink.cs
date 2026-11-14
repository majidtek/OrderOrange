namespace OrderOrange.ApiServer.Services.StoreExport;

/// <summary>How an export column is stored: the writers map these onto Excel cells and Access fields.</summary>
public enum ExportType { Integer, Long, Decimal, Double, Bool, Date, Text }

public sealed record ExportColumn(string Name, ExportType Type);

/// <summary>
/// Where a backup lands. The exporter feeds it one table at a time, one row at a time,
/// so a writer never needs more than the current row in memory.
/// Row values arrive already normalised: int, long, decimal, double, bool, DateTime, string or null.
/// </summary>
public interface IExportSink : IAsyncDisposable
{
    void BeginTable(string name, IReadOnlyList<ExportColumn> columns);
    void WriteRow(object?[] values);
    void EndTable();

    /// <summary>Finishes the file. <paramref name="phase"/> is told when a slow last step starts.</summary>
    Task CompleteAsync(Action<string> phase, CancellationToken ct);
}
