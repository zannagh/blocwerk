// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text;

namespace Blocwerk.Core.Public;

/// <summary>
/// Compares written names loosely: any capitals, composed or decomposed letters, "ä" written as "ae" or "a", "ß" as "ss".
/// Words are compared as text, never as a pattern, because people choose their own names.
/// </summary>
public static class NameFolding
{
    private static readonly Dictionary<char, (string Spelled, string Plain)> Letters = new()
    {
        ['ä'] = ("ae", "a"), ['ö'] = ("oe", "o"), ['ü'] = ("ue", "u"), ['ß'] = ("ss", "ss"), ['ø'] = ("oe", "o"), ['å'] = ("aa", "a"),
        ['æ'] = ("ae", "a"), ['œ'] = ("oe", "o"), ['ł'] = ("l", "l"), ['đ'] = ("d", "d"), ['ð'] = ("d", "d"), ['þ'] = ("th", "th"), ['ı'] = ("i", "i"),
    };

    /// <summary>The words of a text (letters, marks and digits) and where they stand.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The words in order.</returns>
    public static IEnumerable<(string Text, int Start, int End)> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inside = i < text.Length && (char.IsLetterOrDigit(text[i]) || char.IsSurrogate(text[i]) || IsMark(text[i]));
            if (inside && start < 0)
            {
                start = i;
            }
            else if (!inside && start >= 0)
            {
                yield return (text[start..i], start, i);
                start = -1;
            }
        }
    }

    /// <summary>The spellings a word is compared under: umlauts written out, and umlauts dropped.</summary>
    /// <param name="word">One word.</param>
    /// <returns>One or two keys.</returns>
    public static IReadOnlyList<string> Keys(string word)
    {
        var composed = Compose(word).ToLowerInvariant();
        var spelled = Fold(composed, l => l.Spelled);
        var plain = Fold(composed, l => l.Plain);
        return spelled == plain ? [spelled] : [spelled, plain];
    }

    /// <summary>The text without invisible characters, which could split a name unseen, and with composed letters.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to search and show.</returns>
    public static string Visible(string text) =>
        Compose(string.Concat(text.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)));

    // Half a surrogate pair cannot be normalised; such a text is compared as it is.
    private static string Compose(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }

    private static string Fold(string word, Func<(string Spelled, string Plain), string> pick)
    {
        var folded = new StringBuilder(word.Length + 2);
        foreach (var c in word)
        {
            folded.Append(Letters.TryGetValue(c, out var letter) ? pick(letter) : c);
        }

        try
        {
            return string.Concat(folded.ToString().Normalize(NormalizationForm.FormKD).Where(c => !IsMark(c)));
        }
        catch (ArgumentException)
        {
            return folded.ToString();
        }
    }

    private static bool IsMark(char c) =>
        char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
}
