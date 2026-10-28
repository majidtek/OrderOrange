using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace OrderOrange.ApiServer.Controllers;

/// <summary>
/// One paper per ticket for the whole store. When several Partner apps are signed in to the
/// same store (a Windows PC at the counter and a tablet, say), each device's printer engine
/// sees every new order; before printing a kitchen ticket or a bill it asks here, and only
/// the first device to ask prints it (Majed 2026-10-28: "make sure print in Windows and the
/// mobile app is not coming duplicated"). The same device asking again is granted, so a
/// failed print can be retried. Claims live in memory for a day and a half: they only have
/// to outlast the moment two devices see the same order.
/// </summary>
public class PrintClaimsController(IMemoryCache cache) : ApiControllerBase
{
    private static readonly object Gate = new();

    public sealed record PrintClaimRequest(string Key, string Device);
    public sealed record PrintClaimResult(bool Granted, string? HeldBy);

    [HttpPost]
    public ActionResult<PrintClaimResult> Claim(PrintClaimRequest req)
    {
        if (CurrentRestaurantId == 0) return Forbid();
        var key = (req.Key ?? "").Trim();
        var device = (req.Device ?? "").Trim();
        if (key.Length is 0 or > 400 || device.Length is 0 or > 80) return BadRequest(new { message = "Bad claim." });

        var cacheKey = $"printclaim:{CurrentRestaurantId}:{key}";
        lock (Gate)
        {
            if (cache.TryGetValue(cacheKey, out string? holder) && holder is not null)
                return new PrintClaimResult(holder == device, holder == device ? null : holder);
            cache.Set(cacheKey, device, TimeSpan.FromHours(36));
            return new PrintClaimResult(true, null);
        }
    }
}
