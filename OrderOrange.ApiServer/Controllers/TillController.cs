using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace OrderOrange.ApiServer.Controllers;

/// <summary>
/// The shop till (LocalHandler) keeps itself current from here. A folder on the server
/// (<c>Till:Dir</c>, default <c>&lt;content root&gt;/till</c>) holds the latest build as a zip
/// plus <c>version.json</c> — <c>{ "version", "file", "sha256", "notes", "setup" }</c>. Drop a new
/// pair in and every till picks it up on its next check; nothing else to deploy.
/// <c>setup</c>, when present, names the one-file installer partners download first
/// (tools/publish-windows.ps1 writes all of it).
/// </summary>
[ApiController]
[Route("api/till")]
[AllowAnonymous]
public class TillController(IConfiguration config, IWebHostEnvironment env, Services.AdminAlerts alerts) : ControllerBase
{
    private string Dir => config["Till:Dir"] ?? Path.Combine(env.ContentRootPath, "till");

    // Both manifests are tiny and change exactly when a release lands — a browser must never
    // show yesterday's version (Majed 2026-10-18: partner Settings still said 1.0.0 after 1.2.0
    // was published; without Cache-Control the browser kept the old JSON by heuristic).
    [HttpGet("version")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Version()
    {
        var path = Path.Combine(Dir, "version.json");
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/json");
    }

    [HttpGet("download")]
    public IActionResult Download() => Serve("version.json", "application/zip");

    /// <summary>The Windows installer: one exe that installs the till for the current user.</summary>
    [HttpGet("setup")]
    public IActionResult Setup() => Serve("version.json", "application/vnd.microsoft.portable-executable", "setup");

    // ---------- The Android till (OrderOrange.AndroidTill) ----------
    // Same folder, its own manifest: android.json → { "version", "file", "sha256", "notes" }
    // next to the APK. The partner Settings page links here; the terminal side-loads it.

    [HttpGet("android/version")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult AndroidVersion()
    {
        var path = Path.Combine(Dir, "android.json");
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/json");
    }

    [HttpGet("android/download")]
    public IActionResult AndroidDownload() => Serve("android.json", "application/vnd.android.package-archive");

    // ---------- The OrderOrange Partner app (OrderOrange.PartnerApp) ----------
    // The partner portal as an app with its printers built in, for Android and Windows; it
    // replaces the separate Android till in partner Settings. Same folder, one manifest per
    // platform: partner-android.json (APK) and partner-windows.json (zip), written by
    // tools/publish-partner-app.ps1.

    [HttpGet("partner/{platform}/version")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult PartnerAppVersion(string platform)
    {
        if (PartnerManifest(platform) is not { } name) return NotFound();
        var path = Path.Combine(Dir, name);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/json");
    }

    [HttpGet("partner/{platform}/download")]
    public IActionResult PartnerAppDownload(string platform, int? store = null)
    {
        if (PartnerManifest(platform) is not { } name) return NotFound();
        var result = Serve(name, platform == "android" ? "application/vnd.android.package-archive" : "application/zip");
        if (result is PhysicalFileResult) TellAdmins(platform, store);
        return result;
    }

    /// <summary>
    /// One admin notification per download (Majed 2026-11-18). A download can arrive as
    /// several range requests, and a phone retries: only the first request of a download
    /// (no range, or one from byte 0) counts, and the same address + platform is told once
    /// per ten minutes. The app's own updater (a .NET client, no browser) is an update.
    /// </summary>
    private void TellAdmins(string platform, int? store)
    {
        var range = Request.Headers.Range.ToString();
        if (range.Length > 0 && !range.StartsWith("bytes=0-", StringComparison.OrdinalIgnoreCase)) return;
        var ip = Request.Headers["CF-Connecting-IP"].ToString() is { Length: > 0 } cf ? cf
               : HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        var key = $"{ip}|{platform}";
        var now = DateTime.UtcNow;
        lock (RecentDownloads)
        {
            foreach (var old in RecentDownloads.Where(kv => now - kv.Value > TimeSpan.FromMinutes(10)).Select(kv => kv.Key).ToList())
                RecentDownloads.Remove(old);
            if (RecentDownloads.ContainsKey(key)) return;
            RecentDownloads[key] = now;
        }
        var ua = Request.Headers.UserAgent.ToString();
        var update = !ua.Contains("Mozilla", StringComparison.OrdinalIgnoreCase);
        var country = Request.Headers["CF-IPCountry"].ToString();
        alerts.AppDownload(platform, store, Device(ua), country is { Length: 2 } && country != "XX" ? country : null, update);
    }

    private static readonly Dictionary<string, DateTime> RecentDownloads = [];

    /// <summary>A few words about the device from its user agent: enough to tell a phone from a PC.</summary>
    private static string Device(string ua) =>
        ua.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android phone"
        : ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPhone/iPad"
        : ua.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows PC"
        : ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ? "Mac"
        : ua.Length == 0 || !ua.Contains("Mozilla", StringComparison.OrdinalIgnoreCase) ? "the app's own updater"
        : "browser";

    /// <summary>Only the two known platforms map to a manifest — never a name of the caller's choosing.</summary>
    private static string? PartnerManifest(string platform) => platform switch
    {
        "android" => "partner-android.json",
        "windows" => "partner-windows.json",
        _ => null,
    };

    /// <summary>The file a manifest names, from the till folder only — never a path of the caller's choosing.</summary>
    private IActionResult Serve(string manifestName, string contentType, string field = "file")
    {
        var manifest = Path.Combine(Dir, manifestName);
        if (!System.IO.File.Exists(manifest)) return NotFound();
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(manifest));
        var file = doc.RootElement.TryGetProperty(field, out var f) ? f.GetString() : null;
        if (string.IsNullOrEmpty(file) || file.Contains("..") || file.Contains('/') || file.Contains('\\')) return NotFound();
        var path = Path.Combine(Dir, file);
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, contentType, file, enableRangeProcessing: true);
    }
}
