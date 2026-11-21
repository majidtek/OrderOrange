using OrderOrange.ClientCore.Components;
using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// The phone box and the country list reach the whole world (2026-11-21: a restaurant in
/// Bolivia could not enter its +591 mobile and was stuck at the business details step).
/// </summary>
public class WorldPhoneTests
{
    [Theory]
    [InlineData("bo", "+591", 8)]
    [InlineData("pe", "+51", 9)]
    [InlineData("br", "+55", 11)]
    [InlineData("mx", "+52", 10)]
    [InlineData("za", "+27", 9)]
    [InlineData("om", "+968", 8)]
    public void ACountryHasItsDiallingCode(string code, string dial, int digits)
    {
        var c = Assert.Single(PhoneField.Countries, x => x.Code == code);
        Assert.Equal(dial, c.Dial);
        Assert.True(c.MaxDigits >= digits);
    }

    [Fact]
    public void TheListIsClean()
    {
        Assert.Equal("om", PhoneField.Countries[0].Code);   // an empty number still starts on Oman
        Assert.True(PhoneField.Countries.Length > 190);
        Assert.Equal(PhoneField.Countries.Length, PhoneField.Countries.Select(c => c.Code).Distinct().Count());
        Assert.All(PhoneField.Countries, c =>
        {
            Assert.Matches(@"^[a-z]{2}$", c.Code);
            Assert.Matches(@"^\+\d{1,4}$", c.Dial);
            Assert.InRange(c.MaxDigits, 6, 13);
            // The hint never shows more digits than the box accepts.
            Assert.True(c.Hint.Count(ch => ch != ' ') <= c.MaxDigits, c.Name);
        });
    }

    [Fact]
    public void BoliviaIsACountryAShopCanTradeIn()
    {
        var bo = StoreRegions.Find("BO");
        Assert.NotNull(bo);
        Assert.Equal("BOB", bo!.Currency);
        Assert.Equal("BO", StoreRegions.FromTimeZone("America/La_Paz")?.Code);
        Assert.Contains("America/La_Paz", StoreClock.Zones);
        Assert.Equal(StoreRegions.Other, StoreRegions.All[^1].Code);   // "Other country" stays last
        Assert.Equal(StoreRegions.All.Count, StoreRegions.All.Select(r => r.Code).Distinct().Count());
    }

    [Fact]
    public void EveryZoneOnTheListIsOneTheServerKnows()
    {
        foreach (var zone in StoreRegions.All.Select(r => r.TimeZones.FirstOrDefault()).Where(z => z is not null))
            Assert.NotNull(TimeZoneInfo.FindSystemTimeZoneById(zone!));
    }
}
