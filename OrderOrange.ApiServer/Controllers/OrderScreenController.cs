using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderOrange.ApiServer.Data;
using OrderOrange.ApiServer.Services;
using OrderOrange.Shared;

namespace OrderOrange.ApiServer.Controllers;

/// <summary>
/// The customer order screen: a TV in the shop showing which order numbers are being made
/// and which are ready to collect (LOQMA asked for it on 2026-11-30). The TV signs in with
/// nothing but the store's screen code, so it sees order numbers and nothing else: no names,
/// no items, no prices.
/// </summary>
[ApiController]
[Route("api/screen")]
public class OrderScreenController(AppDbContext db, IConfiguration config) : ApiControllerBase
{
    /// <summary>How long a ready order stays up when nobody marks it collected.</summary>
    private static readonly TimeSpan ReadyFor = TimeSpan.FromMinutes(30);

    /// <summary>Orders older than this are not "being made" any more, whatever their status says.</summary>
    private static readonly TimeSpan Today = TimeSpan.FromHours(6);

    /// <summary>The partner's own screen code, for the setup instructions in the partner app.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "RestaurantOwner")]
    public ActionResult<OrderScreenCodeDto> Mine() =>
        CurrentRestaurantId > 0 ? new OrderScreenCodeDto(ScreenCode.For(CurrentRestaurantId)) : Forbid();

    [HttpGet("{code}")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<OrderScreenDto>> Board(string code)
    {
        if (!ScreenCode.TryRead(code, out var storeId)) return NotFound();
        var store = await db.Restaurants.AsNoTracking()
            .Where(r => r.Id == storeId)
            .Select(r => new { r.Name, r.LogoEmoji, r.LogoData })
            .FirstOrDefaultAsync();
        if (store is null) return NotFound();

        // Read the version first: a change that lands while the lists are read then makes the
        // screen's next wait return at once, instead of being missed until the one after.
        var version = StoreChangeNotifier.Instance.Version(storeId);

        // Collections only, counter sales included: a delivery's customer is not in the shop,
        // and food for a table is carried to the table.
        var now = DateTime.Now;
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.RestaurantId == storeId && o.OrderType == OrderType.Pickup
                        && (o.TableName == null || o.TableName == "")
                        && o.PlacedAt >= now - Today
                        && (o.Status == OrderStatus.Pending || o.Status == OrderStatus.Accepted
                            || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.Ready))
            .Select(o => new
            {
                o.Number, o.Status, o.PlacedAt,
                ReadyAt = o.Events.Where(e => e.Status == OrderStatus.Ready).Max(e => (DateTime?)e.At),
            })
            .ToListAsync();

        var preparing = orders.Where(o => o.Status != OrderStatus.Ready)
            .OrderBy(o => o.PlacedAt).Select(o => o.Number).ToList();
        // Newest ready first: the number a customer is waiting for has just appeared at the top.
        var ready = orders.Where(o => o.Status == OrderStatus.Ready && (o.ReadyAt ?? o.PlacedAt) >= now - ReadyFor)
            .OrderByDescending(o => o.ReadyAt ?? o.PlacedAt).Select(o => o.Number).ToList();

        return new OrderScreenDto(store.Name, store.LogoEmoji, MediaLinks.Logo(config, storeId, store.LogoData),
            preparing, ready, version);
    }

    /// <summary>
    /// Long poll: answers as soon as anything about the store's orders changes (the kitchen
    /// marks an order ready, the counter hands one over), or after about 25 seconds.
    /// </summary>
    [HttpGet("{code}/wait")]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<StoreChangeDto>> Wait(string code, long since = 0, CancellationToken ct = default)
    {
        if (!ScreenCode.TryRead(code, out var storeId)) return NotFound();
        var version = await StoreChangeNotifier.Instance.WaitAsync(storeId, since, TimeSpan.FromSeconds(25), ct);
        return new StoreChangeDto(version);
    }
}
