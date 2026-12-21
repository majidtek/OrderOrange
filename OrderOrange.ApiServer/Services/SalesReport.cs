using Microsoft.EntityFrameworkCore;
using OrderOrange.ApiServer.Data;
using OrderOrange.ApiServer.Models;
using OrderOrange.Shared;

namespace OrderOrange.ApiServer.Services;

/// <summary>
/// The daily / period sales report, computed once for everyone who shows it: the partner's
/// /daily-report and the admin's per-partner and all-partner views (Majed 2026-10-14) read the
/// same numbers. Claim = cancelled invoices; Credit = live invoices not yet paid.
/// </summary>
public static class SalesReport
{
    /// <summary>
    /// Clamps a requested span: whole day by default, end after start, at most
    /// <see cref="ReportLimits.MaxDays"/> (the pages refuse a longer pick before asking).
    /// </summary>
    public static (DateTime Start, DateTime End) Span(DateTime? date, DateTime? from, DateTime? to)
    {
        var start = from ?? (date ?? DateTime.Today).Date;
        var end = to ?? start.AddDays(1);
        if (end <= start) end = start.AddMinutes(1);
        if ((end - start).TotalDays > ReportLimits.MaxDays) end = start.AddDays(ReportLimits.MaxDays);
        return (start, end);
    }

    /// <summary>One store's report: summary, dish-by-dish sales and every invoice.</summary>
    public static async Task<DailyInvoicesDto> ForStoreAsync(AppDbContext db, int storeId, DateTime start, DateTime end)
    {
        var rows = await db.Orders
            .Where(o => o.RestaurantId == storeId && o.PlacedAt >= start && o.PlacedAt < end)
            .OrderByDescending(o => o.PlacedAt)
            .Select(o => new
            {
                o.Id, o.Number, o.PlacedAt, o.Total, o.Status, o.TableName, o.IsPaid,
                o.ReplacesOrderId, o.Subtotal, o.TaxAmount, o.Discount, o.DeliveryFee, o.PaymentMethod,
                o.SplitMethod, o.SplitAmount,
                CustomerName = o.Customer.FullName,
                ItemCount = o.Items.Count,
                Quantity = o.Items.Sum(i => (int?)i.Quantity) ?? 0,
                // The real amount: a line of one and a half portions is quantity 1 with measure 1.5.
                Sold = o.Items.Sum(i => (decimal?)(i.Quantity * (i.Measure ?? 1m))) ?? 0m,
            })
            .ToListAsync();

        var ids = rows.Select(r => r.Id).ToList();
        var replacedBy = await db.InvoiceAudits
            .Where(a => a.RestaurantId == storeId && a.ReplacementOrderId != null && ids.Contains(a.OrderId))
            .ToDictionaryAsync(a => a.OrderId, a => a.ReplacementNumber);

        var live = rows.Where(r => r.Status != OrderStatus.Cancelled).ToList();
        var dead = rows.Where(r => r.Status == OrderStatus.Cancelled).ToList();
        var liveIds = live.Select(r => r.Id).ToList();

        var items = await db.OrderItems
            .Where(i => liveIds.Contains(i.OrderId))
            .GroupBy(i => i.Name)
            .Select(g => new SalesItemDto(g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.UnitPrice * i.Quantity),
                g.Sum(i => i.Quantity * (i.Measure ?? 1m))))
            .ToListAsync();
        items = items.OrderByDescending(i => i.Sold ?? i.Quantity).ThenByDescending(i => i.Amount).ToList();

        // What each paid invoice put into every drawer: a mixed payment counts in two of them.
        var paidParts = live.Where(r => r.IsPaid)
            .SelectMany(r => SplitPayment.Parts(r.PaymentMethod, r.Total, r.SplitMethod, r.SplitAmount)).ToList();
        decimal Paid(params PaymentMethod[] methods) => paidParts.Where(p => methods.Contains(p.Method)).Sum(p => p.Amount);

        var summary = new DailyInvoicesSummaryDto(
            rows.Count, live.Count, dead.Count,
            live.Sum(r => r.Total), dead.Sum(r => r.Total), live.Sum(r => r.ItemCount),
            Quantity: live.Sum(r => r.Quantity),
            ClaimQuantity: dead.Sum(r => r.Quantity),
            Tax: live.Sum(r => r.TaxAmount),
            Discounts: live.Sum(r => r.Discount),
            DeliveryFees: live.Sum(r => r.DeliveryFee),
            Credit: live.Where(r => !r.IsPaid).Sum(r => r.Total),
            Subtotal: live.Sum(r => r.Subtotal),
            Cash: Paid(PaymentMethod.CashOnDelivery),
            Card: Paid(PaymentMethod.CardOnDelivery, PaymentMethod.CardOnline),
            Transfer: Paid(PaymentMethod.MobileTransfer),
            Sold: live.Sum(r => r.Sold),
            ClaimSold: dead.Sum(r => r.Sold));

        return new DailyInvoicesDto(summary, rows.Select(r => new InvoiceRowDto(
            r.Id, r.Number, r.PlacedAt, r.Total, r.Status.ToString(), r.TableName,
            r.CustomerName, r.ItemCount, r.IsPaid,
            r.ReplacesOrderId, replacedBy.GetValueOrDefault(r.Id))).ToList(),
            items, start, end);
    }

    /// <summary>Every store with sales in the span, one summary row each, biggest total first.</summary>
    public static async Task<AllStoresReportDto> AllStoresAsync(AppDbContext db, DateTime start, DateTime end)
    {
        // Added up by the database, one row per store: a year across every partner must not
        // pull every order into the API's memory.
        const OrderStatus dead = OrderStatus.Cancelled;
        var sums = await db.Orders
            .Where(o => o.PlacedAt >= start && o.PlacedAt < end)
            .GroupBy(o => o.RestaurantId)
            .Select(g => new
            {
                StoreId = g.Key,
                Live = g.Count(o => o.Status != dead),
                Dead = g.Count(o => o.Status == dead),
                Total = g.Sum(o => o.Status != dead ? o.Total : 0m),
                Tax = g.Sum(o => o.Status != dead ? o.TaxAmount : 0m),
                Discount = g.Sum(o => o.Status != dead ? o.Discount : 0m),
                DeliveryFee = g.Sum(o => o.Status != dead ? o.DeliveryFee : 0m),
                Credit = g.Sum(o => o.Status != dead && !o.IsPaid ? o.Total : 0m),
                DeadTotal = g.Sum(o => o.Status == dead ? o.Total : 0m),
            })
            .ToListAsync();
        var quantities = await db.OrderItems
            .Where(i => i.Order.PlacedAt >= start && i.Order.PlacedAt < end && i.Order.Status != dead)
            .GroupBy(i => i.Order.RestaurantId)
            .Select(g => new { StoreId = g.Key, Quantity = g.Sum(i => i.Quantity) })
            .ToDictionaryAsync(q => q.StoreId, q => q.Quantity);
        var storeIds = sums.Select(r => r.StoreId).ToList();
        var names = await db.Restaurants.Where(r => storeIds.Contains(r.Id))
            .Select(r => new { r.Id, r.Name, r.LogoEmoji }).ToDictionaryAsync(r => r.Id);

        var stores = sums.Select(s =>
        {
            var n = names.GetValueOrDefault(s.StoreId);
            return new StoreReportRowDto(s.StoreId, n?.Name ?? $"#{s.StoreId}", n?.LogoEmoji ?? "",
                s.Live, s.Dead, quantities.GetValueOrDefault(s.StoreId), s.Total,
                s.Tax, s.Discount, s.DeliveryFee, s.Credit, s.DeadTotal);
        }).OrderByDescending(s => s.Total).ToList();

        return new AllStoresReportDto(start, end, stores);
    }
}
