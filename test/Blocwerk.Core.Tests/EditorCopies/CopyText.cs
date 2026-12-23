// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Turns HTML into lines a person can compare, the same on every run and machine: one line per tag or text, ids made while
/// rendering numbered in the order they appear, and long decimals cut (the last digits differ between processors).
/// </summary>
internal sealed partial class CopyText
{
    private readonly Dictionary<string, string> madeIds = [];

    /// <summary>The lines of <paramref name="html"/>. Space between two tags is written as <c>~</c>: how much of it
    /// there is does not matter. An empty attribute loses its <c>=""</c>, which only says how Razor compiled the element.</summary>
    public List<string> Lines(string html) =>
    [
        .. Pieces().Matches(html).Select(m => m.Value).Select(piece =>
            piece[0] == '<' ? Steady(piece.Replace("=\"\"", string.Empty, StringComparison.Ordinal)) : string.IsNullOrWhiteSpace(piece) ? "~" : Steady(Spaces().Replace(piece, " "))),
    ];

    /// <summary><paramref name="text"/> without what differs from run to run.</summary>
    public string Steady(string text)
    {
        text = Ids().Replace(text, m => Name(m.Value));
        text = Decimals().Replace(text, m =>
            Math.Round(double.Parse(m.Value, CultureInfo.InvariantCulture), 6).ToString("0.######", CultureInfo.InvariantCulture));
        return MinusZero().Replace(text, "0");
    }

    /// <summary>What changed from <paramref name="before"/> to <paramref name="after"/>: the lines that went and came, with their numbers.</summary>
    public static IEnumerable<string> Changes(List<string> before, List<string> after)
    {
        var same = CommonTail(before, after);
        int i = 0, j = 0;
        while (i < before.Count || j < after.Count)
        {
            if (i < before.Count && j < after.Count && before[i] == after[j])
            {
                (i, j) = (i + 1, j + 1);
            }
            else if (i < before.Count && (j == after.Count || same[i + 1, j] >= same[i, j + 1]))
            {
                yield return $"- {i + 1}: {before[i++]}";
            }
            else
            {
                yield return $"+ {j + 1}: {after[j++]}";
            }
        }
    }

    // [i, j]: how many lines before[i..] and after[j..] have in common, in order.
    private static int[,] CommonTail(List<string> before, List<string> after)
    {
        var same = new int[before.Count + 1, after.Count + 1];
        for (var i = before.Count - 1; i >= 0; i--)
        {
            for (var j = after.Count - 1; j >= 0; j--)
            {
                same[i, j] = before[i] == after[j] ? same[i + 1, j + 1] + 1 : Math.Max(same[i + 1, j], same[i, j + 1]);
            }
        }

        return same;
    }

    // The tests' own ids start with zeros and stay as they are.
    private string Name(string id)
    {
        if (id.StartsWith("00000000", StringComparison.Ordinal))
        {
            return id;
        }

        var key = id.Replace("-", string.Empty, StringComparison.Ordinal);
        return madeIds.TryGetValue(key, out var name) ? name : madeIds[key] = $"{{id {madeIds.Count + 1}}}";
    }

    [GeneratedRegex("<[^>]*>|[^<]+")]
    private static partial Regex Pieces();

    [GeneratedRegex("\\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|(?<![0-9a-f])[0-9a-f]{32}(?![0-9a-f])|(?<=id=\"[a-z-]+-)[0-9a-f]{8}(?=\")")]
    private static partial Regex Ids();

    // Whether a zero has a sign hangs on the last digit of a sum.
    [GeneratedRegex("(?<![\\w.-])-0(?![\\w.])")]
    private static partial Regex MinusZero();

    [GeneratedRegex("-?\\d+\\.\\d{7,}(E-?\\d+)?")]
    private static partial Regex Decimals();
}
