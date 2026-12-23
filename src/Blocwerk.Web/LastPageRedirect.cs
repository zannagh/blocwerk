using System.Text.RegularExpressions;

namespace Blocwerk.Web;

/// <summary>
/// Validates and resolves the "last page" value the client records into the
/// blocwerk-last-page cookie, so the homepage redirect can only ever send an
/// authenticated user to a safe, local, in-app path.
/// </summary>
/// <remarks>
/// It names the pages worth coming back to instead of the ones to leave out: an address can hold a secret (an invitation, a
/// visitor or share link, a sign-in code), and a page nobody thought of must not be remembered. The list MUST stay the same
/// as REOPENABLE in prefs.js, which writes the cookie and clears one that holds anything else;
/// test/js/fixtures/last-page-routes.json holds both to it.
/// </remarks>
public static partial class LastPageRedirect
{
    private const string Id = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

    private static readonly HashSet<string> QueryKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "view", "browse", "style", "hold", "mine", "boulder", "mode", "tab", "page", "archive", "session",
    };

    /// <summary>
    /// Returns the stored target when it is a safe local path, otherwise the fallback.
    /// </summary>
    public static string Resolve(string? raw, string fallback)
    {
        return IsSafeTarget(raw) ? raw! : fallback;
    }

    /// <summary>
    /// Only follow a stored value that is one of the listed pages, with nothing in its query but what these pages use. That
    /// also rejects absolute ("://") and protocol-relative ("//", "/\") URLs, so the cookie can't be used as an open redirect.
    /// </summary>
    public static bool IsSafeTarget(string? raw)
    {
        if (raw is null || raw.Contains('#'))
        {
            return false;
        }

        var cut = raw.IndexOf('?');
        var path = cut >= 0 ? raw[..cut] : raw;
        var query = cut >= 0 ? raw[(cut + 1)..] : string.Empty;
        return Reopenable().IsMatch(path)
            && query.Split('&', StringSplitOptions.RemoveEmptyEntries).All(p => QueryKeys.Contains(p.Split('=')[0]));
    }

    [GeneratedRegex(
        "^/(?:"
        + "walls(?:/" + Id + "(?:/3d|/inventory)?)?"
        + "|gyms(?:/" + Id + "(?:/(?:sections|boulders)/" + Id + ")?)?"
        + "|public/(?:gyms(?:/" + Id + ")?|walls(?:/" + Id + "(?:/boulders/" + Id + ")?)?)"
        + "|activity(?:/" + Id + ")?|training/(?:hangboard|pullups)|session|profile|guides|tools"
        + @")\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Reopenable();
}
