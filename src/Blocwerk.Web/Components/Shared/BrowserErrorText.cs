// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Makes an error text from a browser fit for the server's log: its first line only, cut, and without what it may quote. A
/// browser quotes data in some errors (the text that is no JSON, the address that did not answer), so everything in quotes
/// goes, except what reads like a name in a script; so do addresses, e-mail addresses, ids and long numbers.
/// </summary>
public static partial class BrowserErrorText
{
    /// <summary>The longest text that is logged.</summary>
    public const int Longest = 300;

    private const string Gone = "…";

    /// <summary>The text of an error.</summary>
    /// <param name="text">What the browser says; further lines (a stack) are dropped.</param>
    /// <returns>One line that quotes nothing.</returns>
    public static string Clean(string? text)
    {
        var line = (text ?? string.Empty)[..Math.Min(text?.Length ?? 0, 2000)].Split('\n', '\r', '\u2028', '\u2029')[0];
        line = Address().Replace(line, Gone);
        line = DoubleQuoted().Replace(line, "\"" + Gone + "\"");
        line = SingleQuoted().Replace(line, m => ScriptName().IsMatch(m.Value) ? m.Value : "'" + Gone + "'");
        line = LongRun().Replace(Mail().Replace(line, Gone), Gone);
        line = new string([.. line.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        return line.Length <= Longest ? line : line[..Longest];
    }

    /// <summary>The place of an error.</summary>
    /// <param name="where">A script's file name and the line, as editor-watch.js writes it.</param>
    /// <returns>The same, or "a page" when it is not a script's: the last part of a page's address can be a key.</returns>
    public static string CleanPlace(string? where) => where is not null && ScriptPlace().IsMatch(where) ? where : "a page";

    [GeneratedRegex(@"[a-z][a-z0-9+.-]*:(//|[^\s'""]*,)[^\s'""]*|(?<![\w.])/[^\s'""]+", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    // To the last quote of the line: what a browser quotes can have quotes of its own. Without an end, the rest goes.
    [GeneratedRegex(@"[""“`](.*[""”`]|.*$)")]
    private static partial Regex DoubleQuoted();

    // An apostrophe inside a word is no end.
    [GeneratedRegex(@"(?<!\w)'(.*?'(?!\w)|.*$)")]
    private static partial Regex SingleQuoted();

    [GeneratedRegex(@"^'[A-Za-z_$][A-Za-z_$.()]{0,60}'$")]
    private static partial Regex ScriptName();

    [GeneratedRegex(@"\S+@\S+")]
    private static partial Regex Mail();

    [GeneratedRegex(@"\d{5,}|[0-9a-f]{8}-[0-9a-f-]{20,}|(?=[\w-]*\d)[\w-]{20,}", RegexOptions.IgnoreCase)]
    private static partial Regex LongRun();

    [GeneratedRegex(@"^[\w.-]{1,80}\.m?js:\d{1,7}\z")]
    private static partial Regex ScriptPlace();
}
