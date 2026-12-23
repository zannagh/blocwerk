// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Web.Redaction;

/// <summary>
/// The parts of addresses that are secrets, this site's and those it calls: whoever reads one in a log could use it. The one list for request
/// logs, traces and our own log lines (<see cref="SecretUrlLogEnricher"/>, <see cref="SecretUrlTraceProcessor"/>). A new
/// route or query parameter that carries a secret belongs here; a guard test fails until somebody decided about it.
/// </summary>
public static class SecretUrlParts
{
    /// <summary>What stands in place of a secret.</summary>
    public const string Redacted = "REDACTED";

    /// <summary>The path parts whose next segment is a secret.</summary>
    public static readonly IReadOnlyList<string> PathsBefore =
    [
        "join", // a wall's invite token, on the page and the API
        "visit", // a visitor link's token, on the page and the API
        "visits", // the open visit of a public wall, on its people's, comments' and clips' routes
        "shared", // a wall's share token: wall, boulder, 3D and inventory pages
        "kiosk/approve", // the code that signs a tablet in
        "3/device", // Apple's address for a push: an iPhone's push token
    ];

    /// <summary>The query keys whose value is a secret, or (email) a person's address.</summary>
    public static readonly IReadOnlyList<string> QueryKeys =
    [
        "token", // a wall's share token on the image, document, model, video and feed routes
        "vt", // a 3D view link's token
        "code", // a sign-in or device link code
        "code_challenge", // what a device link code is checked against
        "state", // the sign-in round trip's state
        "ticket", // the sign-out ticket
        "reauth", // the ticket of a confirmed sign-in, before an account is deleted
        "id", // a live connection's token (/_blazor?id=)
        "access_token",
        "email",
    ];

    // A separator may be percent-encoded, also more than once: a returnUrl carries a whole address in its value.
    private const string Slash = "(?:/|%(?:25)*2F)";
    private const string QueryStart = "(?:^|[?&]|%(?:25)*(?:3F|26))";

    // The slashes are counted, not unbounded: a long run of them must not make a line slow to write.
    // One segment, up to the next separator: every token here is made of letters, digits, - . and _.
    private static readonly Regex Paths = new(
        $"(?<=(?:^|{Slash})(?:{string.Join('|', PathsBefore.Select(p => p.Replace("/", Slash, StringComparison.Ordinal)))}){Slash}{{1,3}})"
        + @"(?:(?!%(?:25)*(?:2F|3F|23|26))[^/?#&\s""'<>])+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // The plain form ends at the next & or #; inside an encoded address the encoded ones end it too.
    private static readonly Regex Values = new(
        $@"(?<=(?:^|[?&])(?:{string.Join('|', QueryKeys)})=)[^&#\s""'<>]+"
        + $@"|(?<={QueryStart}(?:{string.Join('|', QueryKeys)})(?:=|%(?:25)*3D))(?:(?!%(?:25)*(?:23|26))[^&#\s""'<>])+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>What a log line or a trace tag holds as text, with its secrets replaced; null when there is nothing to hide.</summary>
    /// <param name="value">The value: text, an address or a path; anything else holds no address.</param>
    /// <returns>The cleaned text, or null.</returns>
    public static string? Cleaned(object? value)
    {
        var text = value switch
        {
            string s => s,
            Uri uri => uri.OriginalString,
            PathString path => path.Value,
            _ => null,
        };
        return text is not null && Redact(text) is var clean && !ReferenceEquals(clean, text) ? clean : null;
    }

    /// <summary>The text with every secret part of an address in it replaced by <see cref="Redacted"/>.</summary>
    /// <param name="text">A path, a query, a whole address or any text with one in it.</param>
    /// <returns>The same instance when there is nothing to hide.</returns>
    public static string Redact(string text) =>
        text.AsSpan().ContainsAny('/', '=', '%') ? Values.Replace(Paths.Replace(text, Redacted), Redacted) : text;
}
