using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// Products sold by weight (Majed 2026-11-15: "user can insert decimal like 1.5 kilo").
/// The partner's till sends a measure with the line; the line is priced for that measure,
/// keeps a whole-number quantity, and reads "Name 1.5 kg" everywhere — so the tills already
/// installed in shops, which only know Name × Quantity × UnitPrice, still print it right.
/// </summary>
public class WeighedLineTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public WeighedLineTests(ApiFactory factory) => _factory = factory;

    /// <summary>Signs marco in and turns two of his products into "sold by kg" and "sold by piece".</summary>
    private async Task<(HttpClient Client, MenuItemDoc Weighed, MenuItemDoc Counted)> ShopAsync()
    {
        var marco = _factory.CreateClient();
        var login = await marco.SignInAsync("marco@majidfood.com");
        var items = _factory.Services.GetRequiredService<IMongoDatabase>().GetCollection<MenuItemDoc>(CollectionNames.MenuItems);
        var mine = await items.Find(i => i.RestaurantId == login.RestaurantId && i.IsAvailable && i.Status == ProductStatus.Approved)
            .SortBy(i => i.Id).Limit(2).ToListAsync();
        Assert.Equal(2, mine.Count);
        await items.UpdateOneAsync(i => i.Id == mine[0].Id, Builders<MenuItemDoc>.Update.Set(i => i.Unit, "kg").Set(i => i.DiscountPercent, 0m));
        await items.UpdateOneAsync(i => i.Id == mine[1].Id, Builders<MenuItemDoc>.Update.Set(i => i.Unit, "piece"));
        mine[0].Unit = "kg";
        mine[0].DiscountPercent = 0;
        return (marco, mine[0], mine[1]);
    }

    [Fact]
    public async Task CounterSale_OfOneAndAHalfKilos_IsPricedForTheWeight_AndSaysSoInItsName()
    {
        var (marco, weighed, counted) = await ShopAsync();

        var response = await marco.PostAsJsonAsync("api/orders/counter", new PlaceCounterOrderRequest(
            0, PaymentMethod.CashOnDelivery,
            [new PlaceOrderItem(weighed.Id, 1, null, 1.5m), new PlaceOrderItem(counted.Id, 2, null)],
            MarkPaid: true, CounterSale: true));
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<OrderDto>();

        var line = order!.Items.Single(i => i.Measure is not null);
        Assert.Equal($"{weighed.Name} 1.5 kg", line.Name);
        Assert.Equal(1, line.Quantity);                                  // still a whole number, for every till in the field
        Assert.Equal(Math.Round(weighed.Price * 1.5m, 3), line.UnitPrice);
        Assert.Equal(1.5m, line.Measure);
        Assert.Equal("kg", line.Unit);

        var plain = order.Items.Single(i => i.Measure is null);
        Assert.Equal(counted.Name, plain.Name);
        Assert.Equal(2, plain.Quantity);

        // The bill adds up from UnitPrice × Quantity alone, exactly as an old till sums it.
        Assert.Equal(order.Items.Sum(i => i.UnitPrice * i.Quantity), order.Subtotal);
    }

    [Fact]
    public async Task TableBill_KeepsTheWeight_ThroughToTheClosedInvoice()
    {
        var (marco, weighed, _) = await ShopAsync();

        var opened = await marco.PostAsJsonAsync("api/storetabs/open", new OpenTabRequest(0, null, "Walk-in"));
        opened.EnsureSuccessStatusCode();
        var tab = await opened.Content.ReadFromJsonAsync<StoreTabDto>();

        // Two weighings of the same product are two lines.
        var added = await marco.PostAsJsonAsync($"api/storetabs/{tab!.Id}/lines", new AddTabLinesRequest(
            [new PlaceOrderItem(weighed.Id, 1, null, 0.75m), new PlaceOrderItem(weighed.Id, 1, null, 2m)]));
        added.EnsureSuccessStatusCode();
        tab = await added.Content.ReadFromJsonAsync<StoreTabDto>();
        Assert.Equal(2, tab!.Lines.Count);
        Assert.Contains(tab.Lines, l => l.Name == $"{weighed.Name} 0.75 kg" && l.UnitPrice == Math.Round(weighed.Price * 0.75m, 3));
        Assert.Contains(tab.Lines, l => l.Name == $"{weighed.Name} 2 kg" && l.UnitPrice == Math.Round(weighed.Price * 2m, 3));
        Assert.Equal(tab.Lines.Sum(l => l.UnitPrice * l.Quantity), tab.Subtotal);

        var closed = await marco.PostAsJsonAsync($"api/storetabs/{tab.Id}/close", new CloseTabRequest(PaymentMethod.CashOnDelivery));
        closed.EnsureSuccessStatusCode();
        var order = await closed.Content.ReadFromJsonAsync<OrderDto>();
        Assert.Equal(2, order!.Items.Count);
        Assert.All(order.Items, i => Assert.Equal("kg", i.Unit));
        Assert.Equal([0.75m, 2m], order.Items.Select(i => i.Measure!.Value).OrderBy(m => m).ToArray());
        Assert.Equal(tab.Subtotal, order.Subtotal);
    }

    [Fact]
    public async Task AnAmountIsRefused_WhenItIsNotAboveZero_AndACountedProductTakesAFraction()
    {
        var (marco, weighed, counted) = await ShopAsync();

        async Task<HttpStatusCode> Sell(int id, decimal measure) => (await marco.PostAsJsonAsync("api/orders/counter",
            new PlaceCounterOrderRequest(0, PaymentMethod.CashOnDelivery, [new PlaceOrderItem(id, 1, null, measure)],
                MarkPaid: true, CounterSale: true))).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Sell(weighed.Id, 0m));
        Assert.Equal(HttpStatusCode.BadRequest, await Sell(weighed.Id, -2m));
        Assert.Equal(HttpStatusCode.OK, await Sell(weighed.Id, 0.25m));

        // One and a half of a counted product (Majed 2026-11-16: "decimal not working, it round"):
        // a whole-number quantity with the fraction as its measure, priced for it.
        var response = await marco.PostAsJsonAsync("api/orders/counter", new PlaceCounterOrderRequest(
            0, PaymentMethod.CashOnDelivery, [new PlaceOrderItem(counted.Id, 1, null, 1.5m)], MarkPaid: true, CounterSale: true));
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<OrderDto>();
        var line = order!.Items.Single();
        Assert.Equal($"{counted.Name} × 1.5", line.Name);
        Assert.Equal(1, line.Quantity);
        Assert.Equal(1.5m, line.Measure);
        Assert.Equal(Math.Round(counted.Price * (1 - counted.DiscountPercent / 100m), 3) is var each ? Math.Round(each * 1.5m, 3) : 0m, line.UnitPrice);
        Assert.Equal(line.UnitPrice, order.Subtotal);
    }

    [Theory]
    [InlineData("1.5", 1.5)]
    [InlineData("1,5", 1.5)]
    [InlineData("١٫٥", 1.5)]
    [InlineData("۲٫۲۵", 2.25)]
    [InlineData(".750", 0.75)]
    [InlineData(" 2 ", 2)]
    public void WhatTheCashierTypes_IsReadAsAMeasure(string typed, double expected) =>
        Assert.Equal((decimal)expected, Measures.Parse(typed));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1.2.3")]
    [InlineData("100000")]
    public void WhatIsNotAWeight_IsNotRead(string typed) => Assert.Null(Measures.Parse(typed));
}
