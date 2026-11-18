using System.Linq;
using System.Text.RegularExpressions;

namespace OrderOrange.Shared;

/// <summary>
/// What may be typed into the "username" box of a sign-in: a plain typeable USERNAME
/// (owner1, kitchen.ali) or a full email address. One rule, in one place, because it is
/// asked in four: registration (the one-step partner form and the shared sign-in card),
/// adding a teammate, and an owner rewriting their own sign-in. The copies drifted —
/// the team page refused a space while registration happily minted "majed shop", which
/// is then a nuisance to type on a till and impossible to say over a phone
/// (Majed 2026-11-17: "user can not create account with user name with space").
/// </summary>
public static class SignInName
{
    /// <summary>3–40 of letters, digits, dots, dashes or underscores, opening on a letter or digit.</summary>
    private static readonly Regex Username = new(@"^[a-z0-9][a-z0-9._-]{2,39}$", RegexOptions.Compiled);

    /// <summary>The refusal's code — the reader sees it in their own language (LanguageService.ServerError).</summary>
    public const string RuleCode = "tm.usernameRule";

    /// <summary>
    /// True when <paramref name="raw"/> can be a sign-in name. Trimmed and lowered first,
    /// exactly as it will be STORED, so what passes here is what lands in the column —
    /// and a space, anywhere, fails both halves.
    /// </summary>
    public static bool IsValid(string? raw)
    {
        var name = (raw ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0) return false;
        // An email is accepted whole; anything else must look like a username.
        return name.Contains('@')
            ? name.Length is >= 5 and <= 120 && !name.Any(char.IsWhiteSpace)
            : Username.IsMatch(name);
    }
}
