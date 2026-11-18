using System.Net;
using System.Net.Http.Json;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// No account is made with a space in its sign-in name — not a partner's, not a customer's
/// (Majed 2026-11-17: "user can not create account with user name with space";
/// 2026-11-18: "also client like partner can not create user name with space").
/// </summary>
public class SignInNameTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public SignInNameTests(ApiFactory factory) => _factory = factory;

    [Theory]
    [InlineData("majed.shop", true)]
    [InlineData("Owner_1", true)]
    [InlineData("someone@example.com", true)]
    [InlineData("majed shop", false)]
    [InlineData("some one@example.com", false)]
    [InlineData("ab", false)]
    [InlineData("", false)]
    public void TheRule(string name, bool ok) => Assert.Equal(ok, SignInName.IsValid(name));

    [Fact]
    public async Task ACustomer_CannotRegisterWithASpace()
    {
        var client = _factory.CreateClient();
        var bad = await client.PostAsJsonAsync("api/auth/register",
            new RegisterRequest("Space Guest", "space guest@test.com", "+968 9000 0001", "Secret_1", FormToken.Create()));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains(SignInName.RuleCode, await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task APartner_CannotRegisterWithASpace()
    {
        var client = _factory.CreateClient();
        var bad = await client.PostAsJsonAsync("api/auth/register-partner",
            new RegisterPartnerRequest("my store", "my store", "91234560", "chosen-pw-9", "my store", "", Gate: FormToken.Create()));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains(SignInName.RuleCode, await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ACustomer_WithAPlainUsername_IsWelcome()
    {
        var client = _factory.CreateClient();
        (await client.PostAsJsonAsync("api/auth/register",
            new RegisterRequest("Plain Guest", "plain.guest", "+968 9000 0002", "Secret_1", FormToken.Create())))
            .EnsureSuccessStatusCode();
    }
}
