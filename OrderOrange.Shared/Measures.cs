using System.Globalization;

namespace OrderOrange.Shared;

/// <summary>
/// Products sold by weight or volume (Majed 2026-11-15: "user can insert decimal like 1.5
/// kilo"). A bill line for such a product carries a MEASURE — 1.5 for "1.5 kg" — beside its
/// whole-number quantity, and its unit price is already the price of that measure. So every
/// sum that says UnitPrice × Quantity stays right everywhere, including the tills already
/// installed in shops, which have never heard of a measure: they simply print
/// "1 × Tomato 1.5 kg" with the correct money.
/// </summary>
public static class Measures
{
    /// <summary>The largest measure one line may carry.</summary>
    public const decimal Max = 9999m;

    /// <summary>Is this product unit one you weigh or pour, rather than count?</summary>
    public static bool IsMeasured(string? unit) => unit is "kg" or "gram" or "liter";

    /// <summary>The short symbol printed after the number: kg, g, L — read the same in every language.</summary>
    public static string Symbol(string? unit) => unit switch
    {
        "kg" => "kg",
        "gram" => "g",
        "liter" => "L",
        _ => unit ?? "",
    };

    /// <summary>
    /// "1.5 kg" for a product you weigh or pour; "× 1.5" for a counted one sold in a fraction
    /// (one and a half portions). Up to three decimals, never trailing zeros.
    /// </summary>
    public static string Text(decimal measure, string? unit)
    {
        var number = measure.ToString("0.###", CultureInfo.InvariantCulture);
        return IsMeasured(unit) ? $"{number} {Symbol(unit)}" : $"× {number}";
    }

    /// <summary>The line's name as people read it: "Tomato 1.5 kg", "Mojito × 1.5"; the plain name when no amount was set.</summary>
    public static string Label(string name, decimal? measure, string? unit) =>
        measure is { } m ? $"{name} {Text(m, unit)}" : name;

    /// <summary>The price of that much of it, to the baisa.</summary>
    public static decimal Price(decimal perUnit, decimal measure) => Math.Round(perUnit * measure, 3);

    // ---------- What a line really holds (Majed 2026-12-21: "in report and print it round, it
    // should not round"). A line of one and a half portions is stored as quantity 1 with measure
    // 1.5, so anything that showed the bare Quantity said "1". These read the real amount. ----------

    /// <summary>How much a bill line really holds: 2 for two pieces, 1.5 for one and a half, 3 for two lots of 1.5 kg.</summary>
    public static decimal Amount(int quantity, decimal? measure) => quantity * (measure ?? 1m);

    /// <summary>An amount as people write it: "2", "1.5", "0.75" — up to three decimals, never trailing zeros.</summary>
    public static string Num(decimal amount) => amount.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The QTY cell of a line: "2", "1.5", and "1.5 kg" for a product you weigh or pour.</summary>
    public static string Qty(int quantity, decimal? measure, string? unit) =>
        measure is null ? quantity.ToString(CultureInfo.InvariantCulture)
        : IsMeasured(unit) ? $"{Num(Amount(quantity, measure))} {Symbol(unit)}"
        : Num(Amount(quantity, measure));

    /// <summary>The same in front of a name: "2x", "1.5x", "1.5 kg".</summary>
    public static string Times(int quantity, decimal? measure, string? unit) =>
        measure is not null && IsMeasured(unit) ? Qty(quantity, measure, unit) : Qty(quantity, measure, unit) + "x";

    /// <summary>What a line adds to a receipt's "Items" count: a weighed line is one thing, 1.5 portions are 1.5.</summary>
    public static decimal Pieces(int quantity, decimal? measure, string? unit) =>
        measure is not null && IsMeasured(unit) ? quantity : Amount(quantity, measure);

    /// <summary>
    /// The price of ONE piece or kilo on a line whose stored price is the price of its whole
    /// measure. The stored price was rounded to the baisa, so dividing it back can miss by one
    /// (0.350 × 0.25 = 0.088, and 0.088 ÷ 0.25 = 0.352): the roundest price that gives exactly
    /// the stored line price is the one the shop set.
    /// </summary>
    public static decimal PerUnit(decimal linePrice, decimal? measure)
    {
        if (measure is not { } m || m <= 0) return linePrice;
        var raw = linePrice / m;
        for (var decimals = 0; decimals <= 3; decimals++)
        {
            var candidate = Math.Round(raw, decimals);
            if (Price(candidate, m) == linePrice) return candidate;
        }
        return Math.Round(raw, 3);
    }

    /// <summary>The product's own name back from a labelled one: "Tomato 1.5 kg" → "Tomato", "Mojito × 1.5" → "Mojito".</summary>
    public static string Plain(string name, decimal? measure, string? unit)
    {
        if (measure is not { } m) return name;
        var tail = " " + Text(m, unit);
        return name.Length > tail.Length && name.EndsWith(tail, StringComparison.Ordinal) ? name[..^tail.Length] : name;
    }

    /// <summary>
    /// Reads what a cashier typed — "1.5", "1,5", "١٫٥", ".750" — into a measure.
    /// Null when it is not a number above zero and within <see cref="Max"/>.
    /// </summary>
    public static decimal? Parse(string? text) =>
        Number(text) is { } value && value > 0 && value <= Max ? Math.Round(value, 3) : null;

    /// <summary>The largest price a cashier may type for one unit.</summary>
    public const decimal MaxPrice = 100_000m;

    /// <summary>
    /// A price the cashier typed, in the same forgiving way; zero is a price (a free item).
    /// Null when it is not a number from 0 to <see cref="MaxPrice"/>.
    /// </summary>
    public static decimal? ParsePrice(string? text) =>
        Number(text) is { } value && value >= 0 && value <= MaxPrice ? Math.Round(value, 3) : null;

    /// <summary>Western, Arabic-Indic or Persian digits with any decimal mark; null when it is not a plain number.</summary>
    private static decimal? Number(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var chars = new char[text.Length];
        var n = 0;
        foreach (var c in text.Trim())
        {
            if (c is >= '0' and <= '9') chars[n++] = c;
            else if (c is >= '٠' and <= '٩') chars[n++] = (char)('0' + (c - '٠'));   // Arabic-Indic digits
            else if (c is >= '۰' and <= '۹') chars[n++] = (char)('0' + (c - '۰'));   // Persian digits
            else if (c is '.' or ',' or '٫' or '،') chars[n++] = '.';                     // any decimal mark
            else if (c is ' ' or '٬') continue;                                                // thousands space
            else return null;
        }
        return decimal.TryParse(new string(chars, 0, n), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
