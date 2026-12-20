using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using OrderOrange.ApiServer.Data;

namespace OrderOrange.ApiServer.Controllers;

/// <summary>
/// The pictures behind the URLs MediaLinks hands out. Every response carries a week of
/// public cache: the ?v= in the URL changes when the picture does, so serving stale is
/// impossible and re-downloading is pointless — which is the whole point.
/// </summary>
public class MediaController(AppDbContext db, CatalogStore catalog, IMemoryCache cache) : ApiControllerBase
{
    [HttpGet("dish/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Dish(int id) =>
        FromDataUri((await catalog.ApprovedItemAsync(id))?.PhotoData);

    /// <summary>
    /// A product's SMALL picture as an ordinary JPEG file (at most 240 px, about ten KB) — what
    /// the tablet page for old browsers paints its cards with. It used to download every
    /// group's full photos inside JSON at start: 26 MB for a menu of 140 dishes (Majed
    /// 2026-12-20: "make it very more fast"). A real address means the browser and Cloudflare
    /// keep the picture; the ?v= stamp from the light menu changes when the photo does, so a
    /// stamped address never goes stale. JPEG, because old tablets cannot draw WebP.
    /// </summary>
    [HttpGet("dish/{id:int}/small.jpg")]
    [AllowAnonymous]
    public async Task<IActionResult> DishSmall(int id)
    {
        var doc = await catalog.ApprovedPhotoDocAsync(id);
        if (doc is null || string.IsNullOrEmpty(doc.PhotoData)) return NotFound();
        var small = await Services.PhotoThumbs.SmallFor(doc, catalog);   // made once and kept with the product
        var picture = cache.GetOrCreate($"dish-small-jpg:{id}:{doc.PhotoThumbKey}", entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromHours(6);
            return Services.PhotoThumbs.AsJpeg(small);
        });
        if (picture is null) return NotFound();
        Response.Headers.CacheControl = Request.Query.ContainsKey("v")
            ? "public, max-age=31536000, immutable"
            : "public, max-age=604800";
        return File(picture.Value.Bytes, picture.Value.Mime);
    }

    [HttpGet("logo/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Logo(int id) =>
        FromDataUri(await db.Restaurants.Where(r => r.Id == id && r.IsApproved)
            .Select(r => r.LogoData).FirstOrDefaultAsync());

    [HttpGet("banner/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> Banner(int id) =>
        FromDataUri(await db.RestaurantPhotos.Where(p => p.Id == id)
            .Select(p => p.Data).FirstOrDefaultAsync());

    [HttpGet("dishphoto/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> DishPhoto(int id) =>
        FromDataUri(await db.MenuItemPhotos.Where(p => p.Id == id)
            .Select(p => p.Data).FirstOrDefaultAsync());

    /// <summary>"data:image/jpeg;base64,..." → the actual image response.</summary>
    private IActionResult FromDataUri(string? dataUri)
    {
        if (dataUri is not { Length: > 0 } || !dataUri.StartsWith("data:")) return NotFound();
        var comma = dataUri.IndexOf(',');
        if (comma < 0) return NotFound();
        var meta = dataUri[5..comma];                       // "image/jpeg;base64"
        var mime = meta.Split(';')[0];
        if (!mime.StartsWith("image/")) return NotFound();
        byte[] bytes;
        try { bytes = Convert.FromBase64String(dataUri[(comma + 1)..]); }
        catch (FormatException) { return NotFound(); }
        Response.Headers.CacheControl = "public, max-age=604800";
        return File(bytes, mime);
    }
}
