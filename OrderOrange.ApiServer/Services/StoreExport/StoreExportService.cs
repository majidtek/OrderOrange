using System.Security.Cryptography;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.ApiServer.Services.StoreExport;

/// <summary>
/// The partner's "Backup" page: a store asks for a copy of its data as an Excel workbook
/// or an Access database, the copy is prepared in the background, and a download link
/// appears when it is ready.
///
/// Everything here exists to keep that from ever being felt at the tills
/// (Majed 2026-11-15: "make sure it will not make issues on server load"):
///   • ONE copy runs at a time on the whole server; the rest wait in line;
///   • a store has at most one job per format, and a file younger than 15 minutes is
///     handed back as it is instead of being rebuilt on every click;
///   • the data is read in small pages with a pause between them (StoreDataExporter)
///     and written straight to disk, never held in memory;
///   • files live in the temp folder and are removed after an hour; a job is refused
///     while that drive is short on space, and stopped if it runs for half an hour.
/// The request that starts a job returns at once, so nothing waits behind a long HTTP
/// call (Cloudflare gives up on those after 100 seconds anyway).
/// </summary>
public sealed class StoreExportService(IServiceScopeFactory scopes, ILogger<StoreExportService> log)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);   // reuse instead of rebuild
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(60);    // then the file is removed
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);   // a job never runs longer
    private const long MinFreeBytes = 2L * 1024 * 1024 * 1024;

    private sealed class Job
    {
        public required int StoreId;
        public required string Format;
        public required string StoreName;
        public required long Sequence;
        public string Id = Guid.NewGuid().ToString("N");
        public string Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        public volatile string State = "queued";
        public volatile string? Table;
        public long Rows;
        public string? Path;
        public long Size;
        public DateTime? ReadyAt;
        public volatile string? Error;
        public DateTime CreatedAt = DateTime.Now;
    }

    private readonly object _lock = new();
    private readonly Dictionary<(int Store, string Format), Job> _jobs = [];
    private readonly SemaphoreSlim _one = new(1, 1);
    private long _sequence;

    private static string Root => Path.Combine(Path.GetTempPath(), "oo-store-export");

    /// <summary>"xlsx" everywhere; "mdb" where the server can build an Access file.</summary>
    public List<string> Formats { get; } = MdbWriter.Available ? ["xlsx", "mdb"] : ["xlsx"];

    public StoreExportStatusDto Status(int storeId)
    {
        lock (_lock)
        {
            Sweep();
            return new StoreExportStatusDto(Formats,
                _jobs.Values.Where(j => j.StoreId == storeId).OrderBy(j => j.Format).Select(ToDto).ToList());
        }
    }

    /// <summary>Starts a copy — or hands back the one already waiting, running or freshly made.</summary>
    public StoreExportJobDto? Start(int storeId, string storeName, string format)
    {
        format = (format ?? "").Trim().ToLowerInvariant();
        if (!Formats.Contains(format)) return null;
        lock (_lock)
        {
            Sweep();
            if (_jobs.TryGetValue((storeId, format), out var current))
            {
                var busy = current.State is "queued" or "running" or "building";
                var fresh = current.State == "ready" && current.ReadyAt is { } at && DateTime.Now - at < Fresh;
                if (busy || fresh) return ToDto(current);
                Discard(current);
            }
            var job = new Job { StoreId = storeId, Format = format, StoreName = storeName, Sequence = ++_sequence };
            _jobs[(storeId, format)] = job;
            _ = Task.Run(() => RunAsync(job));
            return ToDto(job);
        }
    }

    /// <summary>The finished file behind a download key, while it still exists.</summary>
    public (string Path, string Name, string ContentType)? File(string key)
    {
        lock (_lock)
        {
            Sweep();
            var job = _jobs.Values.FirstOrDefault(j => j.State == "ready" && j.Path is not null
                && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(j.Key), System.Text.Encoding.ASCII.GetBytes(key ?? "")));
            if (job is null || !System.IO.File.Exists(job.Path)) return null;
            var name = $"{Slug(job.StoreName, job.StoreId)}-backup-{job.ReadyAt:yyyyMMdd-HHmm}.{job.Format}";
            var type = job.Format == "mdb"
                ? "application/vnd.ms-access"
                : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            return (job.Path!, name, type);
        }
    }

    // ---------- the one worker ----------

    private async Task RunAsync(Job job)
    {
        await _one.WaitAsync();
        string? dir = null;
        try
        {
            using var limit = new CancellationTokenSource(Limit);
            var ct = limit.Token;
            job.State = "running";

            Directory.CreateDirectory(Root);
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))!);
            if (drive.AvailableFreeSpace < MinFreeBytes)
            {
                job.Error = "space";
                job.State = "failed";
                log.LogWarning("Store export refused for store {Store}: {Free} MB free on {Drive}", job.StoreId, drive.AvailableFreeSpace >> 20, drive.Name);
                return;
            }

            dir = Path.Combine(Root, job.Id);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "backup." + job.Format);
            var started = DateTime.Now;

            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            IExportSink sink = job.Format == "mdb" ? new MdbWriter(dir, file) : new XlsxStreamWriter(file);
            await using (sink)
            {
                await new StoreDataExporter(db, scope.ServiceProvider.GetRequiredService<MongoDB.Driver.IMongoDatabase>()).ExportAsync(job.StoreId, sink, (table, rows) =>
                {
                    job.Table = table;
                    Interlocked.Exchange(ref job.Rows, rows);
                }, ct);
                await sink.CompleteAsync(phase => job.State = phase, ct);
            }

            job.Path = file;
            job.Size = new FileInfo(file).Length;
            job.ReadyAt = DateTime.Now;
            job.State = "ready";
            log.LogInformation("Store export ready: store {Store}, {Format}, {Rows} rows, {Size} KB, {Seconds:0.0}s",
                job.StoreId, job.Format, Interlocked.Read(ref job.Rows), job.Size >> 10, (DateTime.Now - started).TotalSeconds);
        }
        catch (Exception ex)
        {
            job.Error = "failed";
            job.State = "failed";
            log.LogError(ex, "Store export failed: store {Store}, {Format}", job.StoreId, job.Format);
            if (dir is not null) TryRemove(dir);
        }
        finally
        {
            _one.Release();
        }
    }

    // ---------- housekeeping (call under the lock) ----------

    private void Sweep()
    {
        foreach (var (key, job) in _jobs.ToList())
        {
            var expired = job.State == "ready" && job.ReadyAt is { } at && DateTime.Now - at > Keep;
            var stale = job.State == "failed" && DateTime.Now - job.CreatedAt > Keep;
            if (!expired && !stale) continue;
            Discard(job);
            _jobs.Remove(key);
        }

        // Folders left behind by a restart: nothing in memory points at them any more.
        try
        {
            if (!Directory.Exists(Root)) return;
            var known = _jobs.Values.Select(j => j.Id).ToHashSet();
            foreach (var d in Directory.EnumerateDirectories(Root))
                if (!known.Contains(Path.GetFileName(d)) && DateTime.Now - Directory.GetCreationTime(d) > Keep) TryRemove(d);
        }
        catch { /* housekeeping never breaks a request */ }
    }

    private static void Discard(Job job)
    {
        if (job.Path is not null && Path.GetDirectoryName(job.Path) is { } dir) TryRemove(dir);
        job.Path = null;
    }

    private static void TryRemove(string dir)
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* in use: the next sweep takes it */ }
    }

    private StoreExportJobDto ToDto(Job job)
    {
        var state = job.State;
        var ahead = state == "queued"
            ? _jobs.Values.Count(j => j != job && (j.State is "running" or "building" || (j.State == "queued" && j.Sequence < job.Sequence)))
            : 0;
        var ready = state == "ready";
        return new StoreExportJobDto(job.Format, state, job.Table, Interlocked.Read(ref job.Rows), ahead,
            ready ? job.Size : 0, job.ReadyAt, ready ? job.ReadyAt + Keep : null, ready ? job.Key : null,
            job.Error, ready ? job.ReadyAt + Fresh : null);
    }

    private static string Slug(string name, int id)
    {
        var chars = (name ?? "").Trim().ToLowerInvariant()
            .Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-').ToArray();
        var slug = string.Join("-", new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length >= 2 ? slug[..Math.Min(slug.Length, 40)] : $"store-{id}";
    }
}
