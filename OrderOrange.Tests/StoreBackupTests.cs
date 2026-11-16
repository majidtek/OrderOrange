using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// Partner portal → Backup. A store asks for its own data as Excel or Access; the copy is
/// made in the background and downloaded through a keyed link. What matters: the file is a
/// real workbook / database, it holds this store's rows and ONLY this store's, secrets stay
/// out, and a second click does not rebuild the file.
/// </summary>
public class StoreBackupTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public StoreBackupTests(ApiFactory factory) => _factory = factory;

    private static async Task<StoreExportJobDto> WaitReadyAsync(HttpClient client, string format)
    {
        for (var i = 0; i < 240; i++)
        {
            var status = await client.GetFromJsonAsync<StoreExportStatusDto>("api/store-backup");
            var job = status!.Jobs.FirstOrDefault(j => j.Format == format);
            Assert.NotNull(job);
            Assert.NotEqual("failed", job.State);
            if (job.State == "ready") return job;
            await Task.Delay(250);
        }
        throw new TimeoutException($"The {format} backup did not finish.");
    }

    [Fact]
    public async Task ExcelBackup_HoldsThisStoresRows_AndOnlyThisStores()
    {
        var marco = _factory.CreateClient();
        var login = await marco.SignInAsync("marco@majidfood.com");
        var storeId = login.RestaurantId!.Value;

        var status = await marco.GetFromJsonAsync<StoreExportStatusDto>("api/store-backup");
        Assert.Contains("xlsx", status!.Formats);

        var started = await marco.PostAsJsonAsync("api/store-backup/xlsx", new { });
        started.EnsureSuccessStatusCode();
        var ready = await WaitReadyAsync(marco, "xlsx");
        Assert.NotNull(ready.Key);
        Assert.True(ready.SizeBytes > 0);

        // The link needs no token: a plain browser download must work.
        var anonymous = _factory.CreateClient();
        var file = await anonymous.GetAsync($"api/store-backup/file/{ready.Key}");
        file.EnsureSuccessStatusCode();
        Assert.EndsWith(".xlsx", file.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        var bytes = await file.Content.ReadAsByteArrayAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orders = await db.Orders.CountAsync(o => o.RestaurantId == storeId);
        var lines = await db.OrderItems.CountAsync(i => i.Order.RestaurantId == storeId);
        // The catalog lives in MongoDB, so that is where the product sheet must come from.
        var mongo = scope.ServiceProvider.GetRequiredService<MongoDB.Driver.IMongoDatabase>();
        var dishes = (int)await MongoDB.Driver.IMongoCollectionExtensions.CountDocumentsAsync(
            mongo.GetCollection<MenuItemDoc>(CollectionNames.MenuItems), m => m.RestaurantId == storeId);
        Assert.True(orders > 0 && lines > 0 && dishes > 0, "the demo store should have orders, lines and dishes");
        Assert.True(await db.Orders.AnyAsync(o => o.RestaurantId != storeId), "the demo world should have other stores' orders");

        // ClosedXML is a strict reader: if it opens the book, so will Excel.
        using var book = new XLWorkbook(new MemoryStream(bytes));
        static int Rows(IXLWorksheet s) => (s.LastRowUsed()?.RowNumber() ?? 1) - 1;
        static int Col(IXLWorksheet s, string name) =>
            s.Row(1).CellsUsed().First(c => c.GetString() == name).Address.ColumnNumber;

        // The store's own details: a sheet called Partner, and the last one in the book.
        var store = book.Worksheet("Partner");
        Assert.Equal("Partner", book.Worksheets.Last().Name);
        Assert.DoesNotContain(book.Worksheets, s => s.Name == "Restaurant");
        Assert.Equal(1, Rows(store));
        Assert.Equal(storeId, store.Cell(2, Col(store, "Id")).GetValue<int>());
        Assert.DoesNotContain(store.Row(1).CellsUsed(), c => c.GetString().Contains("Password", StringComparison.OrdinalIgnoreCase));

        var orderSheet = book.Worksheet("Order");
        Assert.Equal(orders, Rows(orderSheet));
        var storeColumn = Col(orderSheet, "RestaurantId");
        Assert.All(orderSheet.RowsUsed().Skip(1), r => Assert.Equal(storeId, r.Cell(storeColumn).GetValue<int>()));
        // A bare user id is useless in a spreadsheet: the customer's name rides beside it.
        var nameColumn = Col(orderSheet, "CustomerName");
        Assert.All(orderSheet.RowsUsed().Skip(1), r => Assert.False(string.IsNullOrWhiteSpace(r.Cell(nameColumn).GetString())));
        // Dates arrive as real dates, statuses as words.
        Assert.Equal(XLDataType.DateTime, orderSheet.Cell(2, Col(orderSheet, "PlacedAt")).DataType);
        Assert.Contains(orderSheet.Cell(2, Col(orderSheet, "Status")).GetString(), Enum.GetNames<OrderStatus>());

        Assert.Equal(lines, Rows(book.Worksheet("OrderItem")));
        var menu = book.Worksheet("MenuItem");
        Assert.Equal(dishes, Rows(menu));
        // Embedded photos would bloat the file; they stay out.
        Assert.DoesNotContain(menu.Row(1).CellsUsed(), c => c.GetString().StartsWith("Photo", StringComparison.Ordinal));
        Assert.DoesNotContain(book.Worksheets, s => s.Name is "User" or "PushSubscriptionRow");

        // A second click inside the fresh window hands back the same file.
        var again = await (await marco.PostAsJsonAsync("api/store-backup/xlsx", new { })).Content.ReadFromJsonAsync<StoreExportJobDto>();
        Assert.Equal("ready", again!.State);
        Assert.Equal(ready.Key, again.Key);
    }

    [Fact]
    public async Task AccessBackup_IsARealJetDatabase_WhereTheServerCanBuildOne()
    {
        var sara = _factory.CreateClient();
        await sara.SignInAsync("sara@majidfood.com");
        var status = await sara.GetFromJsonAsync<StoreExportStatusDto>("api/store-backup");
        if (!status!.Formats.Contains("mdb")) return;   // no 32-bit Jet on this machine (not Windows)

        (await sara.PostAsJsonAsync("api/store-backup/mdb", new { })).EnsureSuccessStatusCode();
        var ready = await WaitReadyAsync(sara, "mdb");

        var file = await _factory.CreateClient().GetAsync($"api/store-backup/file/{ready.Key}");
        file.EnsureSuccessStatusCode();
        var bytes = await file.Content.ReadAsByteArrayAsync();
        // Every Jet 4 file opens with this signature; the row counts were already checked
        // by the service against what the helper reported inserting.
        Assert.Equal("Standard Jet DB", System.Text.Encoding.ASCII.GetString(bytes, 4, 15));
    }

    [Fact]
    public async Task OnlyTheStoresOwnPeopleMayAsk_AndAWrongKeyOpensNothing()
    {
        var customer = _factory.CreateClient();
        await customer.SignInAsync("ahmed@majidfood.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("api/store-backup")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsJsonAsync("api/store-backup/xlsx", new { })).StatusCode);

        var nobody = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await nobody.GetAsync("api/store-backup")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await nobody.GetAsync("api/store-backup/file/" + new string('a', 48))).StatusCode);

        var khalid = _factory.CreateClient();
        await khalid.SignInAsync("khalid@majidfood.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await khalid.PostAsJsonAsync("api/store-backup/pdf", new { })).StatusCode);
    }
}
