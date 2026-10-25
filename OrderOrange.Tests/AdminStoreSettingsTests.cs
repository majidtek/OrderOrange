using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderOrange.ApiServer.Data;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>The admin panel's read-only view of one store's full settings.</summary>
public class AdminStoreSettingsTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AdminStoreSettingsTests(ApiFactory factory) => _factory = factory;

    private async Task<int> BurgerBrosAsync(string? smtpPassword = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var store = await db.Restaurants.FirstAsync(r => r.Name == "Burger Bros");
        if (smtpPassword is not null)
        {
            store.SmtpHost = "mail.burgerbros.test";
            store.SmtpPassword = smtpPassword;
            await db.SaveChangesAsync();
        }
        return store.Id;
    }

    [Fact]
    public async Task TheAdminSeesEverything_ButNotTheStoresMailPassword()
    {
        var id = await BurgerBrosAsync(smtpPassword: "s3cret-mail");
        var admin = _factory.CreateClient();
        await admin.SignInAsync("admin@majidfood.com");

        var got = await admin.GetFromJsonAsync<AdminStoreSettingsDto>($"api/restaurants/admin/{id}/settings");

        Assert.Equal("Burger Bros", got!.Store.Name);
        Assert.Equal("sara@majidfood.com", got.OwnerEmail);
        Assert.Equal(7, got.Hours.Count);
        Assert.Equal("mail.burgerbros.test", got.Store.SmtpHost);
        Assert.NotEqual("s3cret-mail", got.Store.SmtpPassword);
        Assert.NotEmpty(got.Store.SmtpPassword);   // the admin still sees that one is set
    }

    [Fact]
    public async Task APartnerCannotReadAnotherStoresSettings()
    {
        var id = await BurgerBrosAsync();
        var marco = _factory.CreateClient();
        await marco.SignInAsync("marco@majidfood.com"); // Bella Napoli

        var response = await marco.GetAsync($"api/restaurants/admin/{id}/settings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
