// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Moderation;

/// <summary>
/// The words refused in text people write: comments, display names, boulder names and rules, gallery captions, wall
/// names and descriptions, hold type, style and product names. A short built-in list of slurs and sexual terms
/// (<c>prohibited-words.txt</c>) plus the operator's own (<c>Blocwerk:ProhibitedWords</c>, env
/// <c>BLOCWERK__PROHIBITEDWORDS</c>, comma-separated). Matched as whole words, ignoring case. A hit refuses the write with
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
        words = new HashSet<string>(BuiltIn.Concat(extra).Select(w => w.ToLowerInvariant()), StringComparer.Ordinal);
    }

    /// <summary>The list the services check; set once at start from the configuration.</summary>
    public static ProhibitedWordList Current { get; internal set; } = new(null);

    /// <summary>How many words are refused.</summary>
    public int Count => words.Count;

    /// <summary>Refuses the write when any of <paramref name="texts"/> contains a refused word.</summary>
    /// <exception cref="UserFacingException">With <see cref="Message"/>.</exception>
    public static void EnsureAllowed(params string?[] texts)
    {
        if (texts.Any(t => !Current.Allows(t)))
        {
            throw new UserFacingException(Message);
        }
    }

    /// <summary>True when <paramref name="text"/> contains none of the words.</summary>
    public bool Allows(string? text) =>
        string.IsNullOrEmpty(text) || !Words(text).Any(words.Contains);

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
