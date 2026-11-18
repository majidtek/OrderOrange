using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OrderOrange.ApiServer.Services;

namespace OrderOrange.Tests;

/// <summary>
/// A Partner app download tells the administrators, once per download (Majed 2026-11-18:
/// "when user download android app or windows app send me notification").
/// </summary>
public class AppDownloadAlertTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AppDownloadAlertTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ADownload_RaisesOneAppAlert()
    {
        var dir = Path.Combine(Path.GetTempPath(), "oo-appdl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(dir, "OrderOrangePartner-android-9.9.9.apk"), [0x50, 0x4B, 3, 4]);
            await File.WriteAllTextAsync(Path.Combine(dir, "partner-android.json"),
                """{ "version": "9.9.9", "file": "OrderOrangePartner-android-9.9.9.apk", "sha256": "x", "notes": "n" }""");
            var factory = _factory.WithWebHostBuilder(b => b.UseSetting("Till:Dir", dir));
            var client = factory.CreateClient();
            var marker = "Test" + Guid.NewGuid().ToString("N")[..8];

            for (var i = 0; i < 2; i++)   // a retry within minutes is the same download
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "api/till/partner/android/download");
                req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Linux; Android 14) Chrome/130");
                req.Headers.TryAddWithoutValidation("CF-Connecting-IP", "203.0.113.77");
                req.Headers.TryAddWithoutValidation("CF-IPCountry", "OM");
                (await client.SendAsync(req)).EnsureSuccessStatusCode();
            }

            var store = factory.Services.GetRequiredService<AdminAlertStore>();
            List<ApiServer.Services.AdminAlertDoc> hits = [];
            for (var t = 0; t < 40 && hits.Count == 0; t++)   // raised in the background
            {
                await Task.Delay(100);
                hits = (await store.RecentAsync(200))
                    .Where(a => a.Kind == "app" && a.Body.Contains("Android phone - OM")).ToList();
            }
            var hit = Assert.Single(hits);
            Assert.Equal("Android app downloaded", hit.Title);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
