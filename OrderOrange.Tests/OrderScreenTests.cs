using System.Net;
using System.Net.Http.Json;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>The customer order screen a shop shows on its TV.</summary>
public class OrderScreenTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public OrderScreenTests(ApiFactory factory) => _factory = factory;

    private async Task<(HttpClient Owner, string Code)> BurgerBrosAsync()
    {
        var sara = _factory.CreateClient();
        await sara.SignInAsync("sara@majidfood.com"); // Burger Bros
        var code = (await sara.GetFromJsonAsync<OrderScreenCodeDto>("api/screen/mine"))!.Code;
        return (sara, code);
    }

    private static async Task<OrderDto> CounterSaleAsync(HttpClient owner)
    {
        var menu = await owner.GetFromJsonAsync<List<MenuCategoryDto>>("api/menu");
        var dish = menu!.SelectMany(c => c.Items).First();
        var response = await owner.PostAsJsonAsync("api/orders/counter", new PlaceCounterOrderRequest(
            0, PaymentMethod.CashOnDelivery, [new PlaceOrderItem(dish.Id, 1, null)], MarkPaid: true, CounterSale: true));
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OrderDto>())!;
    }

    [Fact]
    public async Task AnOrderMovesFromPreparingToReady_ThenLeavesWhenHandedOver()
    {
        var (owner, code) = await BurgerBrosAsync();
        var tv = _factory.CreateClient();   // no sign-in: the TV has only the code
        var order = await CounterSaleAsync(owner);

        var board = await tv.GetFromJsonAsync<OrderScreenDto>($"api/screen/{code}");
        Assert.Equal("Burger Bros", board!.StoreName);
        Assert.Contains(order.Number, board.Preparing);
        Assert.DoesNotContain(order.Number, board.Ready);

        foreach (var step in new[] { "accept", "preparing", "ready" })
            (await owner.PostAsync($"api/orders/{order.Id}/{step}", null)).EnsureSuccessStatusCode();
        board = await tv.GetFromJsonAsync<OrderScreenDto>($"api/screen/{code}");
        Assert.DoesNotContain(order.Number, board!.Preparing);
        Assert.Equal(order.Number, board.Ready.First());   // newest ready on top

        (await owner.PostAsync($"api/orders/{order.Id}/self-delivered", null)).EnsureSuccessStatusCode();
        board = await tv.GetFromJsonAsync<OrderScreenDto>($"api/screen/{code}");
        Assert.DoesNotContain(order.Number, board!.Preparing);
        Assert.DoesNotContain(order.Number, board.Ready);
    }

    [Fact]
    public async Task TheScreenWakesAsSoonAsAnOrderChanges()
    {
        var (owner, code) = await BurgerBrosAsync();
        var tv = _factory.CreateClient();
        var version = (await tv.GetFromJsonAsync<OrderScreenDto>($"api/screen/{code}"))!.Version;

        var waiting = tv.GetFromJsonAsync<StoreChangeDto>($"api/screen/{code}/wait?since={version}");
        await CounterSaleAsync(owner);
        var woke = await waiting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(woke!.Version > version);
    }

    [Fact]
    public async Task AWrongOrMadeUpCodeShowsNothing()
    {
        var (_, code) = await BurgerBrosAsync();
        var storeId = code.Split('-')[0];
        var tv = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await tv.GetAsync($"api/screen/{storeId}-000000")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tv.GetAsync($"api/screen/{storeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tv.GetAsync($"api/screen/{storeId}-000000/wait")).StatusCode);
    }
}
