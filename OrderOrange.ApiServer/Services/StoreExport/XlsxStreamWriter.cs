using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OrderOrange.ApiServer.Services.StoreExport;

/// <summary>
/// Writes an .xlsx straight to disk, row by row. A workbook is a zip of XML parts, so each
/// sheet is streamed into its own zip entry as the rows arrive and nothing is kept in
/// memory — ClosedXML (used for the small report exports) builds the whole workbook in RAM,
/// which a store with a few hundred thousand order lines must not do to the API.
/// </summary>
public sealed class XlsxStreamWriter : IExportSink
{
    private const int MaxRows = 1_048_576;      // Excel's sheet height, header included
    private const int MaxCell = 32_767;         // Excel's cell text limit
    private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private readonly FileStream _file;
    private readonly ZipArchive _zip;
    private readonly List<string> _sheetNames = [];
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly StringBuilder _row = new(1024);

    private StreamWriter? _sheet;
    private IReadOnlyList<ExportColumn> _columns = [];
    private string _table = "";
    private int _part;
    private int _rowIndex;

    public XlsxStreamWriter(string path)
    {
        _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        _zip = new ZipArchive(_file, ZipArchiveMode.Create, leaveOpen: true);
    }

    public void BeginTable(string name, IReadOnlyList<ExportColumn> columns)
    {
        _table = name;
        _columns = columns;
        _part = 1;
        OpenSheet();
    }

    public void WriteRow(object?[] values)
    {
        if (_rowIndex >= MaxRows)
        {
            // The table is taller than a sheet: carry on in "Orders (2)".
            CloseSheet();
            _part++;
            OpenSheet();
        }
        _rowIndex++;
        _row.Clear().Append("<row r=\"").Append(_rowIndex).Append("\">");
        for (var i = 0; i < values.Length && i < _columns.Count; i++)
        {
            var v = values[i];
            if (v is null) continue;
            var cell = ColumnLetters(i) + _rowIndex.ToString(CultureInfo.InvariantCulture);
            switch (v)
            {
                case bool b:
                    _row.Append("<c r=\"").Append(cell).Append("\" t=\"b\"><v>").Append(b ? '1' : '0').Append("</v></c>");
                    break;
                case int n:
                    Number(cell, n.ToString(CultureInfo.InvariantCulture));
                    break;
                case long l when Math.Abs(l) < 1_000_000_000_000_000:
                    Number(cell, l.ToString(CultureInfo.InvariantCulture));
                    break;
                case decimal m:
                    Number(cell, m.ToString(CultureInfo.InvariantCulture));
                    break;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                    Number(cell, d.ToString("R", CultureInfo.InvariantCulture));
                    break;
                case DateTime t when t.Year >= 1900:
                    _row.Append("<c r=\"").Append(cell).Append("\" s=\"2\"><v>")
                        .Append(t.ToOADate().ToString("R", CultureInfo.InvariantCulture)).Append("</v></c>");
                    break;
                case DateTime t:
                    Text(cell, t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), header: false);
                    break;
                default:
                    Text(cell, Convert.ToString(v, CultureInfo.InvariantCulture) ?? "", header: false);
                    break;
            }
        }
        _row.Append("</row>");
        _sheet!.Write(_row);
    }

    public void EndTable() => CloseSheet();

    public async Task CompleteAsync(Action<string> phase, CancellationToken ct)
    {
        CloseSheet();
        if (_sheetNames.Count == 0)
        {
            // Excel refuses a workbook without a sheet.
            _table = "Backup"; _columns = []; _part = 1;
            OpenSheet();
            CloseSheet();
        }

        var sheets = new StringBuilder();
        var rels = new StringBuilder();
        var types = new StringBuilder();
        for (var i = 0; i < _sheetNames.Count; i++)
        {
            var n = i + 1;
            sheets.Append("<sheet name=\"").Append(Escape(_sheetNames[i])).Append("\" sheetId=\"").Append(n)
                  .Append("\" r:id=\"rId").Append(n).Append("\"/>");
            rels.Append("<Relationship Id=\"rId").Append(n)
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                .Append(n).Append(".xml\"/>");
            types.Append("<Override PartName=\"/xl/worksheets/sheet").Append(n)
                 .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
        }

        Part("xl/workbook.xml",
            $"<workbook xmlns=\"{Ns}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>{sheets}</sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels",
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + rels +
            $"<Relationship Id=\"rId{_sheetNames.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
        Part("xl/styles.xml",
            $"<styleSheet xmlns=\"{Ns}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"yyyy\\-mm\\-dd\\ hh:mm:ss\"/></numFmts>" +
            "<fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
            "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"3\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
        Part("_rels/.rels",
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part("[Content_Types].xml",
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
            types + "</Types>");

        _zip.Dispose();
        await _file.FlushAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        try { _sheet?.Dispose(); } catch { /* a half-written sheet of a failed job */ }
        try { _zip.Dispose(); } catch { /* already closed by CompleteAsync, or broken with the job */ }
        await _file.DisposeAsync();
    }

    // ---------- plumbing ----------

    private void OpenSheet()
    {
        var name = SheetName(_table, _part);
        _sheetNames.Add(name);
        var entry = _zip.CreateEntry($"xl/worksheets/sheet{_sheetNames.Count}.xml", CompressionLevel.Fastest);
        _sheet = new StreamWriter(entry.Open(), new UTF8Encoding(false), 1 << 15);
        _sheet.Write($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"{Ns}\">");
        _sheet.Write("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        _sheet.Write("<sheetFormatPr defaultRowHeight=\"15\"/>");
        if (_columns.Count > 0)
            _sheet.Write($"<cols><col min=\"1\" max=\"{_columns.Count}\" width=\"20\" customWidth=\"1\"/></cols>");
        _sheet.Write("<sheetData>");

        _rowIndex = 0;
        if (_columns.Count == 0) return;
        _rowIndex = 1;
        _row.Clear().Append("<row r=\"1\">");
        for (var i = 0; i < _columns.Count; i++) Text(ColumnLetters(i) + "1", _columns[i].Name, header: true);
        _row.Append("</row>");
        _sheet.Write(_row);
    }

    private void CloseSheet()
    {
        if (_sheet is null) return;
        _sheet.Write("</sheetData></worksheet>");
        _sheet.Dispose();
        _sheet = null;
    }

    private void Part(string path, string xml)
    {
        var entry = _zip.CreateEntry(path, CompressionLevel.Fastest);
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        w.Write(xml);
    }

    private void Number(string cell, string text) =>
        _row.Append("<c r=\"").Append(cell).Append("\"><v>").Append(text).Append("</v></c>");

    private void Text(string cell, string text, bool header)
    {
        if (text.Length == 0 && !header) return;
        if (text.Length > MaxCell) text = text[..MaxCell];
        _row.Append("<c r=\"").Append(cell).Append("\" t=\"inlineStr\"").Append(header ? " s=\"1\"" : "")
            .Append("><is><t xml:space=\"preserve\">");
        AppendEscaped(_row, text);
        _row.Append("</t></is></c>");
    }

    /// <summary>XML-escapes and drops what XML 1.0 cannot carry (control characters, lone surrogates).</summary>
    private static void AppendEscaped(StringBuilder sb, string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '\t' or '\n' or '\r': sb.Append(c); break;
                default:
                    if (c < 0x20 || c == 0xFFFE || c == 0xFFFF) break;
                    if (char.IsHighSurrogate(c))
                    {
                        if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { sb.Append(c).Append(text[++i]); }
                        break;
                    }
                    if (char.IsLowSurrogate(c)) break;
                    sb.Append(c);
                    break;
            }
        }
    }

    private static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        AppendEscaped(sb, text);
        return sb.Replace("\"", "&quot;").ToString();
    }

    /// <summary>A sheet name Excel accepts: 31 characters, none of []:*?/\, unique in the book.</summary>
    private string SheetName(string table, int part)
    {
        var clean = new string(table.Select(c => "[]:*?/\\'".Contains(c) ? ' ' : c).ToArray()).Trim();
        if (clean.Length == 0) clean = "Sheet";
        var suffix = part > 1 ? $" ({part})" : "";
        var name = clean[..Math.Min(clean.Length, 31 - suffix.Length)] + suffix;
        for (var n = 2; !_used.Add(name); n++)
        {
            var tail = $" ~{n}";
            name = clean[..Math.Min(clean.Length, 31 - suffix.Length - tail.Length)] + tail + suffix;
        }
        return name;
    }

    private static string ColumnLetters(int index)
    {
        Span<char> buf = stackalloc char[4];
        var pos = buf.Length;
        for (var n = index + 1; n > 0; n = (n - 1) / 26) buf[--pos] = (char)('A' + (n - 1) % 26);
        return new string(buf[pos..]);
    }
}
