using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// "Ask quantity and price before adding" (Majed 2026-11-16): a store switch in Settings,
/// and a POS line that may carry the cashier's own price. The price is honoured only for a
/// role that may change prices; the switch survives an older app that never sends it.
/// </summary>
public class PosAskOnAddTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public PosAskOnAddTests(ApiFactory factory) => _factory = factory;

    private async Task<(HttpClient Owner, MenuItemDoc Counted, MenuItemDoc Weighed)> ShopAsync(string email)
    {
        var owner = _factory.CreateClient();
        var login = await owner.SignInAsync(email);
        var items = _factory.Services.GetRequiredService<IMongoDatabase>().GetCollection<MenuItemDoc>(CollectionNames.MenuItems);
        var mine = await items.Find(i => i.RestaurantId == login.RestaurantId && i.IsAvailable && i.Status == ProductStatus.Approved)
            .SortBy(i => i.Id).Limit(2).ToListAsync();
        Assert.Equal(2, mine.Count);
        await items.UpdateOneAsync(i => i.Id == mine[0].Id, Builders<MenuItemDoc>.Update.Set(i => i.Unit, "piece").Set(i => i.DiscountPercent, 0m));
        await items.UpdateOneAsync(i => i.Id == mine[1].Id, Builders<MenuItemDoc>.Update.Set(i => i.Unit, "kg").Set(i => i.DiscountPercent, 0m));
        return (owner, mine[0], mine[1]);
    }

    private static Task<HttpResponseMessage> Sell(HttpClient till, params PlaceOrderItem[] items) =>
        till.PostAsJsonAsync("api/orders/counter", new PlaceCounterOrderRequest(
            0, PaymentMethod.CashOnDelivery, [.. items], MarkPaid: true, CounterSale: true));

    [Fact]
    public async Task TheOwnersOwnPrice_IsWhatTheLineCosts_PerPieceAndPerKilo()
    {
        var (owner, counted, weighed) = await ShopAsync("khalid@majidfood.com");

        var response = await Sell(owner,
            new PlaceOrderItem(counted.Id, 3, null, null, 0.750m),     // three at 0.750 each
            new PlaceOrderItem(weighed.Id, 1, null, 2m, 1.250m));      // 2 kg at 1.250 a kilo
        response.EnsureSuccessStatusCode();
        var order = await response.Content.ReadFromJsonAsync<OrderDto>();

        var pieces = order!.Items.Single(i => i.Measure is null);
        Assert.Equal(0.750m, pieces.UnitPrice);
        Assert.Equal(3, pieces.Quantity);

        var kilos = order.Items.Single(i => i.Measure is not null);
        Assert.Equal(2.500m, kilos.UnitPrice);
        Assert.Equal($"{weighed.Name} 2 kg", kilos.Name);

        Assert.Equal(3 * 0.750m + 2.500m, order.Subtotal);
    }

    [Fact]
    public async Task ACashier_MayNotChangeAPrice_ButSellsAtTheShelfPrice()
    {
        var (owner, counted, _) = await ShopAsync("yuki@majidfood.com");
        (await owner.PostAsJsonAsync("api/team", new SaveStoreMemberRequest(
            "Till One", "till.one.tests", StoreRole.Cashier, "Pas_123"))).EnsureSuccessStatusCode();

        var cashier = _factory.CreateClient();
        await cashier.SignInAsync("till.one.tests");

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Sell(cashier, new PlaceOrderItem(counted.Id, 1, null, null, 0.001m))).StatusCode);

        // The shelf price itself is no change, and no price at all is the everyday sale.
        (await Sell(cashier, new PlaceOrderItem(counted.Id, 1, null, null, counted.Price))).EnsureSuccessStatusCode();
        var plain = await Sell(cashier, new PlaceOrderItem(counted.Id, 1, null));
        plain.EnsureSuccessStatusCode();
        Assert.Equal(counted.Price, (await plain.Content.ReadFromJsonAsync<OrderDto>())!.Items.Single().UnitPrice);
    }

    [Fact]
    public async Task ANegativeOrAbsurdPrice_IsRefused()
    {
        var (owner, counted, _) = await ShopAsync("raj@majidfood.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await Sell(owner, new PlaceOrderItem(counted.Id, 1, null, null, -1m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Sell(owner, new PlaceOrderItem(counted.Id, 1, null, null, 1_000_000m))).StatusCode);
        (await Sell(owner, new PlaceOrderItem(counted.Id, 1, null, null, 0m))).EnsureSuccessStatusCode();   // a free item is a price
    }

    [Fact]
    public async Task TheSettingsSwitch_IsSaved_AndAnOlderAppCannotTurnItOff()
    {
        var owner = _factory.CreateClient();
        await owner.SignInAsync("sara@majidfood.com");
        var mine = await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine");
        Assert.False(mine!.PosAskOnAdd);

        UpdateRestaurantRequest Request(bool? ask) => new(
            mine.Name, mine.Description, mine.CuisineId, mine.LogoEmoji, mine.BannerColor, mine.Area, mine.Street, mine.Phone,
            mine.DeliveryFee, mine.MinOrder, mine.AvgPrepMinutes, mine.StoreType, mine.AllowsPickup, mine.TaxPercent, mine.PosDefaultOpen,
            PosAskOnAdd: ask);

        (await owner.PutAsJsonAsync("api/restaurants/mine", Request(true))).EnsureSuccessStatusCode();
        Assert.True((await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskOnAdd);

        // An app built before the switch existed sends nothing for it: the choice stays.
        (await owner.PutAsJsonAsync("api/restaurants/mine", Request(null))).EnsureSuccessStatusCode();
        Assert.True((await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskOnAdd);

        (await owner.PutAsJsonAsync("api/restaurants/mine", Request(false))).EnsureSuccessStatusCode();
        Assert.False((await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskOnAdd);
    }

    [Fact]
    public async Task TheGroupsThatAsk_AreSaved_KeptByAnOlderApp_AndClearedBackToAll()
    {
        var owner = _factory.CreateClient();
        await owner.SignInAsync("marco@majidfood.com");
        var mine = await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine");
        Assert.Empty(mine!.PosAskCategoryIds ?? []);

        UpdateRestaurantRequest Request(List<int>? groups) => new(
            mine.Name, mine.Description, mine.CuisineId, mine.LogoEmoji, mine.BannerColor, mine.Area, mine.Street, mine.Phone,
            mine.DeliveryFee, mine.MinOrder, mine.AvgPrepMinutes, mine.StoreType, mine.AllowsPickup, mine.TaxPercent, mine.PosDefaultOpen,
            PosAskOnAdd: true, PosAskCategoryIds: groups);

        (await owner.PutAsJsonAsync("api/restaurants/mine", Request([12, 15, 12]))).EnsureSuccessStatusCode();
        Assert.Equal([12, 15], (await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskCategoryIds);

        // An app built before this list existed sends nothing for it: the choice stays.
        (await owner.PutAsJsonAsync("api/restaurants/mine", Request(null))).EnsureSuccessStatusCode();
        Assert.Equal([12, 15], (await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskCategoryIds);

        // Nothing ticked = every product asks again.
        (await owner.PutAsJsonAsync("api/restaurants/mine", Request([]))).EnsureSuccessStatusCode();
        Assert.Empty((await owner.GetFromJsonAsync<MyRestaurantDto>("api/restaurants/mine"))!.PosAskCategoryIds ?? []);
    }

    [Fact]
    public async Task AProductGroup_CarriesItsOwnAskSwitch_AndAnOlderAppLeavesItAlone()
    {
        var owner = _factory.CreateClient();
        await owner.SignInAsync("yuki@majidfood.com");
        var group = (await owner.GetFromJsonAsync<List<MenuCategoryDto>>("api/menu"))!.First();
        Assert.False(group.AskOnAdd);

        async Task<bool> Ask() => (await owner.GetFromJsonAsync<List<MenuCategoryDto>>("api/menu?light=true"))!.Single(c => c.Id == group.Id).AskOnAdd;

        (await owner.PutAsJsonAsync($"api/menu/categories/{group.Id}",
            new SaveCategoryRequest(group.Name, group.SortOrder, group.Names, true))).EnsureSuccessStatusCode();
        Assert.True(await Ask());

        // An app built before the switch existed sends no AskOnAdd: the group keeps it.
        (await owner.PutAsJsonAsync($"api/menu/categories/{group.Id}",
            new SaveCategoryRequest(group.Name, group.SortOrder, group.Names))).EnsureSuccessStatusCode();
        Assert.True(await Ask());

        (await owner.PutAsJsonAsync($"api/menu/categories/{group.Id}",
            new SaveCategoryRequest(group.Name, group.SortOrder, group.Names, false))).EnsureSuccessStatusCode();
        Assert.False(await Ask());
    }

    [Theory]
    [InlineData("0.750", 0.75)]
    [InlineData("0", 0)]
    [InlineData("٢٫٥", 2.5)]
    [InlineData("3,2", 3.2)]
    public void ATypedPrice_IsRead(string typed, double expected) => Assert.Equal((decimal)expected, Measures.ParsePrice(typed));

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("x")]
    [InlineData("1000000")]
    public void WhatIsNotAPrice_IsNotRead(string typed) => Assert.Null(Measures.ParsePrice(typed));
}
