using OrderOrange.Shared;

namespace OrderOrange.Tests;

/// <summary>
/// A kitchen ticket printed again by hand says so on top, in the kitchen's language, and a
/// normal ticket does not (Majed 2026-11-18: "show in header title this is reprint").
/// </summary>
public class KitchenReprintTests
{
    private static readonly KitchenTicket.Line[] Lines = [new(1, 2, "Chelo Kabab", null)];

    [Fact]
    public void AReprintedTicket_IsHeadedReprint()
    {
        var html = KitchenTicket.Html("1339", DateTime.Now, "T4", null, null, Lines, 80, reprint: true);
        Assert.Contains("REPRINT", html);
        Assert.True(html.IndexOf("REPRINT", StringComparison.Ordinal) < html.IndexOf("#1339", StringComparison.Ordinal));
    }

    [Fact]
    public void ANormalTicket_IsNot()
    {
        var html = KitchenTicket.Html("1339", DateTime.Now, "T4", null, null, Lines, 80);
        Assert.DoesNotContain("REPRINT", html);
    }

    [Fact]
    public void TheWordFollowsTheKitchenLanguage()
    {
        var html = KitchenTicket.Html("1339", DateTime.Now, "T4", null, null, Lines, 80,
            strings: TicketStrings.For("ar"), reprint: true);
        Assert.Contains("إعادة طباعة", html);
    }
}
