using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderOrange.ApiServer.Data;
using OrderOrange.ApiServer.Services.StoreExport;
using OrderOrange.Shared;

namespace OrderOrange.ApiServer.Controllers;

/// <summary>
/// Partner portal → Backup: the store's own data as an Excel workbook or an Access
/// database (Majed 2026-11-15: "user can get backup of its data in excel and access").
/// Guarded by the Settings key — the owner, or a role the owner gave Settings to.
/// The work itself is queued and throttled in <see cref="StoreExportService"/>.
/// </summary>
[Route("api/store-backup")]
[Authorize(Roles = "RestaurantOwner")]
public class StoreBackupController(StoreExportService exports, AppDbContext db) : ApiControllerBase
{
    [HttpGet]
    public ActionResult<StoreExportStatusDto> Status()
    {
        if (CurrentRestaurantId == 0) return Forbid();
        if (Deny(Perm.Settings) is { } no) return (ActionResult)no;
        return exports.Status(CurrentRestaurantId);
    }

    /// <summary>Queues a copy and returns at once; the page polls <see cref="Status"/>.</summary>
    [HttpPost("{format}")]
    public async Task<ActionResult<StoreExportJobDto>> Start(string format)
    {
        if (CurrentRestaurantId == 0) return Forbid();
        if (Deny(Perm.Settings) is { } no) return (ActionResult)no;
        var name = await db.Restaurants.Where(r => r.Id == CurrentRestaurantId).Select(r => r.Name).FirstOrDefaultAsync();
        if (name is null) return NotFound();
        var job = exports.Start(CurrentRestaurantId, name, format);
        return job is null ? BadRequest(new { message = "That file format is not available." }) : job;
    }

    /// <summary>
    /// The finished file. Anonymous on purpose: a browser download cannot carry the
    /// portal's bearer token, so the link carries a long random key instead, which only
    /// the store's own status call hands out and which dies with the file after an hour.
    /// </summary>
    [HttpGet("file/{key}")]
    [AllowAnonymous]
    public IActionResult Download(string key)
    {
        if (exports.File(key) is not { } file) return NotFound();
        return PhysicalFile(file.Path, file.ContentType, file.Name, enableRangeProcessing: true);
    }
}
