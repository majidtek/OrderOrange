using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OrderOrange.ApiServer.Services.StoreExport;

/// <summary>
/// Writes a Microsoft Access database (.mdb, opens in every Access version).
///
/// The only Access engine a stock Windows Server carries is the 32-bit Jet 4.0, which a
/// 64-bit API cannot load. So the rows are first streamed into plain tab-separated staging
/// files, and a small 32-bit helper (Windows' own 32-bit PowerShell, running the script
/// below at below-normal priority) creates the database and inserts them. The heavy part
/// therefore runs OUTSIDE the API process and yields the CPU to it.
/// Nothing has to be installed on the server for this.
/// </summary>
public sealed class MdbWriter(string workDir, string outputPath) : IExportSink
{
    private static readonly string SystemX86 = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
    private static readonly string Helper = Path.Combine(SystemX86, "WindowsPowerShell", "v1.0", "powershell.exe");
    private static readonly TimeSpan HelperLimit = TimeSpan.FromMinutes(20);

    /// <summary>True where the 32-bit Jet engine and its helper host exist (a 64-bit Windows).</summary>
    public static bool Available { get; } =
        OperatingSystem.IsWindows() && Environment.Is64BitOperatingSystem
        && File.Exists(Helper) && File.Exists(Path.Combine(SystemX86, "msjet40.dll"));

    private sealed record ColumnDef(string Name, string Type);
    private sealed record TableDef(string Name, string File, List<ColumnDef> Columns, long Rows);

    private readonly List<TableDef> _tables = [];
    private readonly StringBuilder _line = new(512);
    private StreamWriter? _stage;
    private IReadOnlyList<ExportColumn> _columns = [];
    private int[] _longest = [];
    private string _name = "";
    private string _file = "";
    private long _rows;

    public void BeginTable(string name, IReadOnlyList<ExportColumn> columns)
    {
        _name = name;
        _columns = columns;
        _longest = new int[columns.Count];
        _rows = 0;
        _file = $"t{_tables.Count + 1}.tsv";
        _stage = new StreamWriter(Path.Combine(workDir, _file), false, new UTF8Encoding(false), 1 << 15);
    }

    public void WriteRow(object?[] values)
    {
        _line.Clear();
        for (var i = 0; i < _columns.Count; i++)
        {
            if (i > 0) _line.Append('\t');
            var v = i < values.Length ? values[i] : null;
            switch (v)
            {
                case null: _line.Append("\\N"); break;
                case bool b: _line.Append(b ? '1' : '0'); break;
                case int n: _line.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case long l: _line.Append(l.ToString(CultureInfo.InvariantCulture)); break;
                case decimal m: _line.Append(m.ToString(CultureInfo.InvariantCulture)); break;
                case double d: _line.Append(double.IsNaN(d) || double.IsInfinity(d) ? "\\N" : d.ToString("R", CultureInfo.InvariantCulture)); break;
                // Jet's calendar starts in the year 100.
                case DateTime t: _line.Append(t.Year < 100 ? "\\N" : t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)); break;
                default:
                    var text = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
                    if (text.Length > _longest[i]) _longest[i] = text.Length;
                    AppendEscaped(text);
                    break;
            }
        }
        _stage!.WriteLine(_line);
        _rows++;
    }

    public void EndTable()
    {
        if (_stage is null) return;
        _stage.Dispose();
        _stage = null;
        // Short text can be sorted and filtered in Access; anything longer needs a memo field.
        // A Jet record also holds only about 2,000 characters outside its memo fields, so in
        // a table with many text columns the widest ones become memos until a full row fits.
        var memo = new HashSet<int>();
        var shortText = new List<int>();
        for (var i = 0; i < _columns.Count; i++)
        {
            if (_columns[i].Type != ExportType.Text) continue;
            if (_longest[i] > 255) memo.Add(i); else shortText.Add(i);
        }
        var budget = shortText.Sum(i => _longest[i]);
        foreach (var i in shortText.OrderByDescending(i => _longest[i]))
        {
            if (budget <= 1500) break;
            memo.Add(i);
            budget -= _longest[i];
        }

        var columns = _columns.Select((c, i) => new ColumnDef(c.Name, c.Type switch
        {
            ExportType.Integer => "int",
            ExportType.Long or ExportType.Double => "double",   // Jet has no 64-bit integer
            ExportType.Decimal => "money",
            ExportType.Bool => "bool",
            ExportType.Date => "date",
            _ => memo.Contains(i) ? "memo" : "text",
        })).ToList();
        _tables.Add(new TableDef(_name, _file, columns, _rows));
    }

    public async Task CompleteAsync(Action<string> phase, CancellationToken ct)
    {
        EndTable();
        phase("building");
        await File.WriteAllTextAsync(Path.Combine(workDir, "manifest.json"),
            JsonSerializer.Serialize(new { tables = _tables }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
            new UTF8Encoding(false), ct);
        var script = Path.Combine(workDir, "build-mdb.ps1");
        await File.WriteAllTextAsync(script, Script, new UTF8Encoding(true), ct);   // BOM: Windows PowerShell reads it as UTF-8

        var psi = new ProcessStartInfo(Helper)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = workDir,
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-Dir", workDir, "-Out", outputPath })
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("The Access helper did not start.");
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* already gone, or not ours to set */ }
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(HelperLimit);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* it ended on its own */ }
            throw;
        }

        var output = await stdout;
        var errors = await stderr;
        if (process.ExitCode != 0 || !output.Contains("\nOK", StringComparison.Ordinal) && !output.StartsWith("OK", StringComparison.Ordinal))
            throw new InvalidOperationException($"The Access helper failed ({process.ExitCode}): {Tail(errors.Length > 0 ? errors : output)}");

        // The helper reports what it inserted; a table that came up short is a failed backup, not a quiet one.
        var written = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('\t')).Where(p => p.Length == 3 && p[0] == "TABLE")
            .ToDictionary(p => p[1], p => long.Parse(p[2], CultureInfo.InvariantCulture));
        foreach (var t in _tables)
            if (!written.TryGetValue(t.Name, out var n) || n != t.Rows)
                throw new InvalidOperationException($"The Access file holds {n} of {t.Rows} rows of {t.Name}.");

        // The staging files have done their job.
        foreach (var f in Directory.EnumerateFiles(workDir).Where(f => !string.Equals(f, outputPath, StringComparison.OrdinalIgnoreCase)))
            try { File.Delete(f); } catch { /* swept with the folder later */ }
    }

    public ValueTask DisposeAsync()
    {
        _stage?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>One row per line: tabs, line breaks and backslashes are escaped; other control characters dropped.</summary>
    private void AppendEscaped(string text)
    {
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\': _line.Append("\\\\"); break;
                case '\t': _line.Append("\\t"); break;
                case '\n': _line.Append("\\n"); break;
                case '\r': _line.Append("\\r"); break;
                default: if (c >= 0x20) _line.Append(c); break;
            }
        }
    }

    private static string Tail(string text) => text.Length <= 600 ? text.Trim() : text[^600..].Trim();

    /// <summary>
    /// Runs in 32-bit Windows PowerShell: creates the .mdb with ADOX, one table per staging
    /// file, typed columns, parameterised inserts in transactions of 5,000 rows.
    /// </summary>
    private const string Script = """
        param([string]$Dir, [string]$Out)
        $ErrorActionPreference = 'Stop'
        $inv = [Globalization.CultureInfo]::InvariantCulture
        $manifest = [IO.File]::ReadAllText((Join-Path $Dir 'manifest.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
        $cs = "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=$Out"
        $catalog = New-Object -ComObject ADOX.Catalog
        [void]$catalog.Create($cs)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($catalog)
        $one = [string][char]1
        $conn = New-Object System.Data.OleDb.OleDbConnection $cs
        $conn.Open()
        try {
            foreach ($t in $manifest.tables) {
                $cols = @($t.columns)
                $count = $cols.Count
                $defs = New-Object string[] $count
                $names = New-Object string[] $count
                $marks = New-Object string[] $count
                $kinds = New-Object int[] $count
                $insert = $conn.CreateCommand()
                for ($i = 0; $i -lt $count; $i++) {
                    $names[$i] = '[' + $cols[$i].name + ']'
                    $marks[$i] = '?'
                    switch ($cols[$i].type) {
                        'int'    { $sql = 'LONG';      $db = 'Integer';      $kinds[$i] = 1 }
                        'double' { $sql = 'DOUBLE';    $db = 'Double';       $kinds[$i] = 2 }
                        'money'  { $sql = 'CURRENCY';  $db = 'Currency';     $kinds[$i] = 3 }
                        'bool'   { $sql = 'BIT';       $db = 'Boolean';      $kinds[$i] = 4 }
                        'date'   { $sql = 'DATETIME';  $db = 'Date';         $kinds[$i] = 5 }
                        'text'   { $sql = 'TEXT(255)'; $db = 'VarWChar';     $kinds[$i] = 0 }
                        default  { $sql = 'MEMO';      $db = 'LongVarWChar'; $kinds[$i] = 0 }
                    }
                    $defs[$i] = $names[$i] + ' ' + $sql
                    [void]$insert.Parameters.Add((New-Object System.Data.OleDb.OleDbParameter(('p' + $i), [System.Data.OleDb.OleDbType]$db)))
                }
                $rows = 0
                if ($count -gt 0) {
                    $create = $conn.CreateCommand()
                    $create.CommandText = 'CREATE TABLE [' + $t.name + '] (' + ($defs -join ', ') + ')'
                    [void]$create.ExecuteNonQuery()
                    $insert.CommandText = 'INSERT INTO [' + $t.name + '] (' + ($names -join ', ') + ') VALUES (' + ($marks -join ', ') + ')'
                    $reader = New-Object System.IO.StreamReader((Join-Path $Dir $t.file), [Text.Encoding]::UTF8)
                    $tx = $conn.BeginTransaction()
                    $insert.Transaction = $tx
                    try {
                        while ($null -ne ($line = $reader.ReadLine())) {
                            $f = $line.Split("`t")
                            for ($i = 0; $i -lt $count; $i++) {
                                $v = $f[$i]
                                if ($v -ceq '\N' -or $v.Length -eq 0) { $insert.Parameters[$i].Value = [DBNull]::Value; continue }
                                $k = $kinds[$i]
                                if ($k -eq 0) {
                                    if ($v.IndexOf('\') -ge 0) { $v = $v.Replace('\\', $one).Replace('\n', "`n").Replace('\r', "`r").Replace('\t', "`t").Replace($one, '\') }
                                    $insert.Parameters[$i].Value = $v
                                }
                                elseif ($k -eq 1) { $insert.Parameters[$i].Value = [int]::Parse($v, $inv) }
                                elseif ($k -eq 2) { $insert.Parameters[$i].Value = [double]::Parse($v, $inv) }
                                elseif ($k -eq 3) { $insert.Parameters[$i].Value = [decimal]::Parse($v, $inv) }
                                elseif ($k -eq 4) { $insert.Parameters[$i].Value = ($v -eq '1') }
                                else { $insert.Parameters[$i].Value = [datetime]::ParseExact($v, 'yyyy-MM-dd HH:mm:ss', $inv) }
                            }
                            [void]$insert.ExecuteNonQuery()
                            $rows++
                            if ($rows % 5000 -eq 0) { $tx.Commit(); $tx = $conn.BeginTransaction(); $insert.Transaction = $tx }
                        }
                        $tx.Commit()
                    }
                    finally { $reader.Close() }
                }
                [Console]::Out.WriteLine("TABLE`t" + $t.name + "`t" + $rows)
            }
        }
        finally { $conn.Close() }
        [Console]::Out.WriteLine('OK')
        """;
}
