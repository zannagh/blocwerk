// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Moderation;

/// <summary>
/// The words refused in text people write: comments, display names, boulder names and rules, gallery captions, wall
/// names and descriptions, hold type, style and product names. A short built-in list of slurs and sexual terms
/// (<c>prohibited-words.txt</c>) plus the operator's own (<c>Blocwerk:ProhibitedWords</c>, env
/// <c>BLOCWERK__PROHIBITEDWORDS</c>, comma-separated). Matched as whole words, ignoring case, after compatibility
/// normalisation (full-width and styled letters read as plain ones) and with format characters (zero-width spaces, soft
/// hyphens) and combining marks (grapheme joiners, variation selectors) taken out. A hit refuses the write with
/// <see cref="Message"/>; nothing is rewritten, and text already stored is left alone.
/// </summary>
public sealed class ProhibitedWordList
{
    /// <summary>The configuration key, under the <c>Blocwerk</c> section.</summary>
    public const string Key = "ProhibitedWords";

    /// <summary>The environment variable.</summary>
    public const string EnvironmentVariable = "BLOCWERK__PROHIBITEDWORDS";

    /// <summary>The refusal shown where the client shows a save error.</summary>
    public const string Message = "This text contains words that aren't allowed on Blocwerk.";

    private const string ResourceName = "Blocwerk.Core.Moderation.prohibited-words.txt";

    private static readonly string[] BuiltIn = LoadBuiltIn();

    private readonly HashSet<string> words;

    public ProhibitedWordList(string? extraCommaSeparated)
    {
        var extra = (extraCommaSeparated ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        words = new HashSet<string>(BuiltIn.Concat(extra).Select(w => Clean(w).ToLowerInvariant()), StringComparer.Ordinal);
        Unmatchable = extra.Where(w => Clean(w) is var word && (word.Length == 0 || !word.All(char.IsLetterOrDigit))).ToArray();
    }

    /// <summary>The list the services check; set once at start from the configuration.</summary>
    public static ProhibitedWordList Current { get; internal set; } = new(null);

    /// <summary>How many words are refused.</summary>
    public int Count => words.Count;

    /// <summary>
    /// The operator's entries with a space or punctuation in them. Text is matched word by word, so these never match;
    /// the start logs them.
    /// </summary>
    public IReadOnlyList<string> Unmatchable { get; }

    /// <summary>Logs a warning naming the <see cref="Unmatchable"/> entries, if there are any.</summary>
    public void WarnUnmatchable(ILogger logger)
    {
        if (Unmatchable.Count > 0)
        {
            logger.LogWarning(
                "{Count} prohibited word entries contain a space or punctuation and can never match; list single words only: {Entries}",
                Unmatchable.Count,
                string.Join(", ", Unmatchable));
        }
    }

    /// <summary>Refuses the write when any of <paramref name="texts"/> contains a refused word.</summary>
    /// <exception cref="UserFacingException">With <see cref="Message"/>.</exception>
    public static void EnsureAllowed(params string?[] texts)
    {
        if (texts.Any(t => !Current.Allows(t)))
        {
            throw new UserFacingException(Message);
        }
    }

    /// <summary>
    /// Refuses an edit that changes <paramref name="stored"/> to a <paramref name="value"/> with a refused word. A value
    /// that is unchanged (after trimming) passes, so a form saved again around older text is not refused.
    /// </summary>
    /// <exception cref="UserFacingException">With <see cref="Message"/>.</exception>
    public static void EnsureAllowedChange(string? value, string? stored)
    {
        if (!AllowsChange(value, stored))
        {
            throw new UserFacingException(Message);
        }
    }

    /// <summary>False when changing <paramref name="stored"/> to <paramref name="value"/> brings in a refused word.</summary>
    public static bool AllowsChange(string? value, string? stored) =>
        string.Equals(value?.Trim(), stored?.Trim(), StringComparison.Ordinal) || Current.Allows(value);

    /// <summary>True when <paramref name="text"/> contains none of the words.</summary>
    public bool Allows(string? text) =>
        string.IsNullOrEmpty(text) || !Words(Clean(text)).Any(words.Contains);

    // Full-width and styled letters as plain ones, and no zero-width or other format characters or leftover combining
    // marks (a grapheme joiner, a variation selector) that split a word. NFKC has already composed the accented letters.
    private static string Clean(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (char.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    // Every run of letters and digits, lower case: "Nice,crimp!" is "nice" and "crimp".
    private static IEnumerable<string> Words(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var inWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (inWord && start < 0)
            {
                start = i;
            }
            else if (!inWord && start >= 0)
            {
                yield return text[start..i].ToLowerInvariant();
                start = -1;
            }
        }
    }

    private static string[] LoadBuiltIn()
    {
        using var stream = typeof(ProhibitedWordList).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !line.StartsWith('#'))
            .ToArray();
    }
}
