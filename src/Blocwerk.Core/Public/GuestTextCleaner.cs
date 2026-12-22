// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Public;

/// <summary>
/// Takes people out of a comment before a guest reads it. A full name or handle of somebody with a made-up name becomes
/// that name. A part of a name on its own ("Anna", "Annas") becomes "someone": many first names are ordinary words too,
/// and a made-up name in the place of one would give the real one away. A name that is an ordinary word is replaced too
/// often, on purpose. The names of people shown as themselves stay, unless somebody else has the same.
/// </summary>
public sealed class GuestTextCleaner
{
    /// <summary>What stands for a person who is not named.</summary>
    public const string Someone = "someone";

    /// <summary>What stands for a link, an e-mail address or a phone number.</summary>
    public const string Removed = "[removed]";

    private const RegexOptions Linear = RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // The most words of a name, and the most characters between two of them.
    private const int LongestName = 8;
    private const int WidestGap = 3;

    private static readonly char[] Digits = [.. "0123456789"];

    // Fixed patterns that run in linear time, whatever the comment holds.
    private static readonly Regex Contact = new(
        @"[\w.+-]+@[\w-]+(\.[\w-]+)+|[a-z][a-z0-9+.-]*://\S+|www\.\S+|([\w-]+\.)+(com|net|org|info|de|at|ch|eu|uk|fr|it|es|nl|be|pl|cz|dk|se|no|io|me|app|gg|tv|co|ly|xyz|page|link|site|online|club|social)\b(/\S*)?|([\w-]+\.)+[a-z]{2,}/\S*|\+?\d([ ()/.-]{0,2}\d){8,}",
        Linear);

    private static readonly Regex Handle = new(@"@[\w][\w.-]*", Linear);

    // Words that are part of many names or handles and point at nobody.
    private static readonly HashSet<string> Common =
    [
        "the", "der", "die", "das", "den", "dem", "von", "van", "vom", "zu", "zum", "zur", "de", "da", "di", "du", "la", "le", "el", "al", "and", "und",
        "climb", "climbs", "climber", "climbers", "climbing", "boulder", "boulders", "bouldering", "bouldert", "kletterer", "klettern", "wall", "gym",
    ];

    // By spelling, words run together: whole names as handles, whole names of several words, and single parts. A null
    // value keeps the text: it names somebody shown as themselves.
    private readonly Dictionary<string, string?> handles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> whole = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> parts = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="GuestTextCleaner"/> class.</summary>
    /// <param name="shown">Per person who is shown, how.</param>
    /// <param name="people">Everybody whose name could stand in a comment.</param>
    public GuestTextCleaner(IReadOnlyDictionary<Guid, GuestIdentity> shown, IReadOnlyList<GuestPerson> people)
    {
        foreach (var person in people)
        {
            var identity = shown.GetValueOrDefault(person.Id);
            var full = identity is null ? Someone : identity.MadeUp ? identity.Name : null;
            foreach (var name in person.Aliases.Prepend(person.Name))
            {
                Learn(name, full, full is null ? null : Someone);
            }
        }
    }

    /// <summary>The comment as a guest reads it.</summary>
    /// <param name="text">The comment as written.</param>
    /// <param name="removeContacts">
    /// True to take out every link, e-mail address and phone number: the author does not share their info. Otherwise only
    /// those that name somebody else.
    /// </param>
    /// <returns>The cleaned text.</returns>
    public string Clean(string text, bool removeContacts)
    {
        text = NameFolding.Visible(text);
        var result = new StringBuilder(text.Length);
        var at = 0;
        foreach (Match contact in Contact.Matches(text))
        {
            CleanHandles(text[at..contact.Index], result);
            result.Append(removeContacts || Names(contact.Value) ? Removed : contact.Value);
            at = contact.Index + contact.Length;
        }

        CleanHandles(text[at..], result);
        return result.ToString();
    }

    private static void Add(Dictionary<string, string?> to, string key, string? value) =>
        to[key] = !to.TryGetValue(key, out var there) || there == value ? value : Someone; // two people, one name: nobody's

    // A word as it stands, without the digits of a handle ("anna92") and without a genitive ("Annas").
    private static IEnumerable<string> Spellings(IReadOnlyList<string> keys) =>
        keys.SelectMany(key => new[] { key, key.TrimEnd(Digits), key.EndsWith('s') ? key[..^1] : key }).Where(k => k.Length > 1).Distinct();

    // The words run together, from the keys of each: folding is the slow part, so a text's words are folded once.
    private static IEnumerable<string> Joined(IReadOnlyList<IReadOnlyList<string>> words)
    {
        var spelled = string.Concat(words.Take(words.Count - 1).Select(keys => keys[0]));
        var plain = string.Concat(words.Take(words.Count - 1).Select(keys => keys[^1]));
        return Spellings(words[^1]).SelectMany(last => new[] { spelled + last, plain + last }).Distinct();
    }

    private static bool Find(Dictionary<string, string?> names, IEnumerable<string> keys, out string? replacement)
    {
        foreach (var key in keys)
        {
            if (names.TryGetValue(key, out replacement))
            {
                return true;
            }
        }

        replacement = null;
        return false;
    }

    private void Learn(string name, string? full, string? part)
    {
        var words = NameFolding.Words(NameFolding.Visible(name)).Select(w => w.Text).ToList();
        if (words.Count == 0)
        {
            return;
        }

        foreach (var end in NameFolding.Keys(words[^1]).Select((key, i) => string.Concat(words.Take(words.Count - 1).Select(w => At(w, i))) + key))
        {
            Add(handles, end, full);
            if (words.Count > 1)
            {
                Add(whole, end, full);
            }
        }

        foreach (var key in words.SelectMany(NameFolding.Keys).SelectMany(k => new[] { k, k.TrimEnd(Digits) }).Distinct())
        {
            if (key.Length > 1 && !key.All(char.IsDigit) && !Common.Contains(key))
            {
                Add(parts, key, part);
            }
        }

        // The spelling with umlauts written out, or the one without them.
        static string At(string word, int spelling) => NameFolding.Keys(word) is var keys && spelling < keys.Count ? keys[spelling] : keys[^1];
    }

    private bool Names(string contact)
    {
        var cleaned = new StringBuilder();
        CleanNames(contact, cleaned);
        return cleaned.ToString() != contact;
    }

    // "@somebody": a member's handle, or an account elsewhere that nobody here can judge.
    private void CleanHandles(string text, StringBuilder result)
    {
        var at = 0;
        foreach (Match handle in Handle.Matches(text))
        {
            CleanNames(text[at..handle.Index], result);
            var name = handle.Value.TrimEnd('.', '-');
            var words = NameFolding.Words(name).Select(w => NameFolding.Keys(w.Text)).ToList();
            result.Append(words.Count > 0 && Find(handles, Joined(words), out var replacement) ? replacement ?? name : Someone);
            at = handle.Index + name.Length;
        }

        CleanNames(text[at..], result);
    }

    // One pass, the longest name first: what was put in is never looked at again.
    private void CleanNames(string text, StringBuilder result)
    {
        var words = NameFolding.Words(text).ToList();
        var keys = words.ConvertAll(w => NameFolding.Keys(w.Text));
        var at = 0;
        for (var i = 0; i < words.Count;)
        {
            var (count, replacement) = NameAt(words, keys, i);
            if (replacement is not null)
            {
                result.Append(text, at, words[i].Start - at).Append(replacement);
                at = words[i + count - 1].End;
            }

            i += Math.Max(count, 1);
        }

        result.Append(text, at, text.Length - at);
    }

    // How many words from the i-th on are a name (0 for none), and what stands for it (null keeps it).
    private (int Words, string? Replacement) NameAt(List<(string Text, int Start, int End)> words, List<IReadOnlyList<string>> keys, int i)
    {
        var longest = 1;
        while (longest < LongestName && i + longest < words.Count && words[i + longest].Start - words[i + longest - 1].End <= WidestGap)
        {
            longest++;
        }

        for (var count = longest; count > 0; count--)
        {
            if (Find(whole, Joined(keys.GetRange(i, count)), out var name))
            {
                // Run together it may be an ordinary word: then no made-up name either.
                return (count, count == 1 && name is not null ? Someone : name);
            }
        }

        if (!Find(parts, Spellings(keys[i]), out var part))
        {
            return (0, null);
        }

        // "Anna B.": the initial goes with the name.
        var initial = part is not null && longest > 1 && words[i + 1].Text.Length == 1 && char.IsUpper(words[i + 1].Text[0]);
        return (initial ? 2 : 1, part);
    }
}
