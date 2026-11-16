namespace OrderOrange.Shared;

/// <summary>
/// How long a span the sales reports accept. The server and the pages read the same number,
/// so a longer pick is refused with a message instead of being cut short in silence (Majed
/// 2026-11-16: 1 Jan → 16 Nov showed only 1 Jan → 4 Apr under the old 93-day cap).
/// </summary>
public static class ReportLimits
{
    /// <summary>A whole year, leap day and a few weeks of slack included.</summary>
    public const int MaxDays = 400;
}
