using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// Admin → Partner reports over a long custom span (Majed 2026-11-16: "this report in admin
/// have bug … on date range"). 1 Jan → 16 Nov was cut to 93 days without a word. Now a year
/// is answered in full, and the all-partner row adds up to the partner's own report.
/// </summary>
public class AdminReportSpanTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AdminReportSpanTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task AYearLongSpan_IsAnsweredInFull_AndBothViewsAgree()
    {
        var marco = _factory.CreateClient();
        var storeId = (await marco.SignInAsync("marco@majidfood.com")).RestaurantId!.Value;

        // One of the store's orders moved 200 days back: outside 93 days, inside a year.
        int oldId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.Where(o => o.RestaurantId == storeId && o.Status != OrderStatus.Cancelled)
                .OrderBy(o => o.Id).FirstAsync();
            order.PlacedAt = DateTime.Now.AddDays(-200);
            await db.SaveChangesAsync();
            oldId = order.Id;
        }

        var from = DateTime.Today.AddDays(-300);
        var to = DateTime.Today.AddDays(1);
        var admin = _factory.CreateClient();
        await admin.SignInAsync("admin@majidfood.com");

        var all = await admin.GetFromJsonAsync<AllStoresReportDto>(
            $"api/admin/reports/stores?from={from:yyyy-MM-ddTHH:mm}&to={to:yyyy-MM-ddTHH:mm}");
        Assert.Equal(to, all!.To);   // not cut short
        var row = Assert.Single(all.Stores, s => s.StoreId == storeId);

        var one = await admin.GetFromJsonAsync<DailyInvoicesDto>(
            $"api/admin/reports/stores/{storeId}?from={from:yyyy-MM-ddTHH:mm}&to={to:yyyy-MM-ddTHH:mm}");
        Assert.Equal(to, one!.To);
        Assert.Contains(one.Rows, r => r.Id == oldId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var inSpan = db.Orders.Where(o => o.RestaurantId == storeId && o.PlacedAt >= from && o.PlacedAt < to);
            Assert.Equal(await inSpan.CountAsync(o => o.Status != OrderStatus.Cancelled), row.Invoices);
            Assert.Equal(await inSpan.CountAsync(o => o.Status == OrderStatus.Cancelled), row.Cancelled);
        }

        // The all-partner row (added up by the database) and the partner's report agree.
        var s = one.Summary;
        Assert.Equal(s.Total, row.Total);
        Assert.Equal(s.Quantity, row.Quantity);
        Assert.Equal(s.Tax, row.Tax);
        Assert.Equal(s.Discounts, row.Discounts);
        Assert.Equal(s.Credit, row.Credit);
        Assert.Equal(s.CancelledTotal, row.CancelledTotal);
    }

    [Fact]
    public async Task PartnerSalesReport_TakesAMonthsLongCustomSpan_ChartedByMonth()
    {
        var marco = _factory.CreateClient();
        var storeId = (await marco.SignInAsync("marco@majidfood.com")).RestaurantId!.Value;
        int oldId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.Where(o => o.RestaurantId == storeId
                    && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Rejected)
                .OrderByDescending(o => o.Id).FirstAsync();
            order.PlacedAt = DateTime.Today.AddDays(-150).AddHours(12);
            await db.SaveChangesAsync();
            oldId = order.Id;
        }

        var from = DateTime.Today.AddDays(-200);
        var to = DateTime.Today;
        var sales = await marco.GetFromJsonAsync<SalesSummaryDto>(
            $"api/restaurants/mine/report/sales?period=week&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var expected = await db.Orders.CountAsync(o => o.RestaurantId == storeId
                && o.PlacedAt >= from && o.PlacedAt < to.AddDays(1)
                && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Rejected);
            Assert.Equal(expected, sales!.Orders);   // the order 150 days back is counted (it was cut at 30)
        }
        var months = (to.Year - from.Year) * 12 + to.Month - from.Month + 1;
        Assert.Equal(months, sales.Buckets.Count);   // one bar per month, not 200 per day
        Assert.Equal(sales.Orders, sales.Buckets.Sum(b => b.Orders));
    }

    [Fact]
    public async Task ASpanLongerThanTheLimit_IsStillCappedAtTheLimit()
    {
        var admin = _factory.CreateClient();
        await admin.SignInAsync("admin@majidfood.com");
        var from = DateTime.Today.AddDays(-ReportLimits.MaxDays - 50);
        var all = await admin.GetFromJsonAsync<AllStoresReportDto>(
            $"api/admin/reports/stores?from={from:yyyy-MM-ddTHH:mm}&to={DateTime.Today:yyyy-MM-ddTHH:mm}");
        Assert.Equal(from.AddDays(ReportLimits.MaxDays), all!.To);
    }
}
