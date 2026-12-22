// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Public;

/// <summary>
/// Takes people out of a comment before a guest reads it: whoever is not shown as themselves becomes "someone", by their
/// whole name, by a part of it ("Anna", "Annas") and by every other name of theirs. Many names are ordinary words too
/// ("send it", "top rope"), and a made-up name in the place of one would give the real one away, so the made-up name
/// stands only for a handle behind an "@". A name that is an ordinary word is replaced too often, on purpose. The name
/// somebody is shown by stays, unless somebody else has the same.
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

    // Fixed patterns that run in linear time, whatever the comment holds. Whose mail address or phone number it is cannot
    // be told, so those go from every comment.
    private static readonly Regex Contact = new(
        @"(?<private>[\w.+-]+@[\w-]+(\.[\w-]+)+)|[a-z][a-z0-9+.-]*://\S+|www\.\S+|([\w-]+\.)+(com|net|org|info|de|at|ch|eu|uk|fr|it|es|nl|be|pl|cz|dk|se|no|io|me|app|gg|tv|co|ly|xyz|page|link|site|online|club|social)\b(/\S*)?|([\w-]+\.)+[a-z]{2,}/\S*|(?<private>\+?\d([ ()/.-]{0,2}\d){8,})",
        Linear);

    private static readonly Regex InsideLink = new(@"@|\d([ ()/.-]{0,2}\d){8,}", Linear);

    private static readonly Regex Handle = new(@"@[\w][\w.-]*", Linear);

    // Words that are part of many names or handles and point at nobody.
    private static readonly HashSet<string> Common =
    [
        "the", "der", "die", "das", "den", "dem", "von", "van", "vom", "zu", "zum", "zur", "de", "da", "di", "du", "la", "le", "el", "and", "und",
        "climb", "climbs", "climber", "climbers", "climbing", "boulder", "boulders", "bouldering", "bouldert", "kletterer", "klettern", "wall", "gym",
    ];

    // By spelling, words run together. What stands for a handle behind an "@"; null keeps it: it is somebody's shown name.
    private readonly Dictionary<string, string?> handles = new(StringComparer.Ordinal);

    // Whole names, and single parts of them: whether the word may stay, as the name somebody is shown by.
    private readonly Dictionary<string, bool> whole = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> parts = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="GuestTextCleaner"/> class.</summary>
    /// <param name="shown">Per person who is shown, how.</param>
    /// <param name="people">Everybody whose name could stand in a comment.</param>
    public GuestTextCleaner(IReadOnlyDictionary<Guid, GuestIdentity> shown, IReadOnlyList<GuestPerson> people)
    {
        foreach (var person in people)
        {
            var identity = shown.GetValueOrDefault(person.Id);
            var asThemselves = identity is { MadeUp: false };
            var own = asThemselves ? Learn(identity!.Name, null, []) : [];

            // Somebody who shares chose the name they are shown by; their other names stay with the members.
            foreach (var name in asThemselves ? person.Aliases : person.Aliases.Prepend(person.Name))
            {
                Learn(name, identity is { MadeUp: true } ? identity.Name : Someone, own);
            }
        }
    }

    /// <summary>The comment as a guest reads it.</summary>
    /// <param name="text">The comment as written.</param>
    /// <param name="removeLinks">
    /// True to take out every link: the author does not share their info. Otherwise only those that name somebody else or
    /// hold a mail address or a phone number. Mail addresses and phone numbers themselves always go.
    /// </param>
    /// <returns>The cleaned text.</returns>
    public string Clean(string text, bool removeLinks)
    {
        text = NameFolding.Visible(text);
        var result = new StringBuilder(text.Length);
        var at = 0;
        foreach (Match contact in Contact.Matches(text))
        {
            CleanHandles(text[at..contact.Index], result);
            var remove = removeLinks || contact.Groups["private"].Success || Tells(contact.Value) || Tells(Decoded(contact.Value));
            result.Append(remove ? Removed : contact.Value);
            at = contact.Index + contact.Length;
        }

        CleanHandles(text[at..], result);
        return result.ToString();
    }

    /// <summary>Whether a text that is shown as it is written names somebody who is not shown as themselves.</summary>
    /// <param name="text">The text.</param>
    /// <returns>True when a comment with this text would be changed.</returns>
    public bool NamesSomebody(string text)
    {
        text = NameFolding.Visible(text);
        return Clean(text, removeLinks: false) != text;
    }

    // Two people, one name: nobody's.
    private static void Add(Dictionary<string, string?> to, string key, string? value) =>
        to[key] = !to.TryGetValue(key, out var there) || there == value ? value : Someone;

    private static void Add(Dictionary<string, bool> to, string key, bool stays) => to[key] = stays && to.GetValueOrDefault(key, true);

    // A word as it stands, without the digits of a handle ("anna92") and without a genitive ("Annas"). One letter alone is
    // no name, but it can end one: "Ma-x".
    private static IEnumerable<string> Spellings(IReadOnlyList<string> keys) =>
        keys.SelectMany(key => new[] { key, key.TrimEnd(Digits), key.EndsWith('s') ? key[..^1] : key }).Where(k => k.Length > 0).Distinct();

    // The words run together, from the keys of each: folding is the slow part, so a text's words are folded once.
    private static IEnumerable<string> Joined(IReadOnlyList<IReadOnlyList<string>> words)
    {
        var spelled = string.Concat(words.Take(words.Count - 1).Select(keys => keys[0]));
        var plain = string.Concat(words.Take(words.Count - 1).Select(keys => keys[^1]));
        return Spellings(words[^1]).SelectMany(last => new[] { spelled + last, plain + last }).Distinct();
    }

    // Whether one of the spellings is a name, and if so whether it stays: only when all of them may.
    private static bool? Stays(Dictionary<string, bool> names, IEnumerable<string> keys)
    {
        bool? stays = null;
        foreach (var key in keys)
        {
            if (names.TryGetValue(key, out var one))
            {
                stays = one && stays != false;
            }
        }

        return stays;
    }

    private static bool IsTelling(string key) => key.Length > 1 && !key.All(char.IsDigit) && !Common.Contains(key);

    // Learns a name, but none of the spellings in "except", and returns the spellings it learned.
    private HashSet<string> Learn(string name, string? handle, HashSet<string> except)
    {
        var learned = new HashSet<string>(StringComparer.Ordinal);
        var words = NameFolding.Words(NameFolding.Visible(name)).Select(w => NameFolding.Keys(w.Text)).ToList();
        if (words.Count == 0)
        {
            return learned;
        }

        // The spelling with umlauts written out, and the one without them.
        foreach (var key in new[] { string.Concat(words.Select(keys => keys[0])), string.Concat(words.Select(keys => keys[^1])) }.Distinct().Where(k => !except.Contains(k)))
        {
            learned.Add(key);
            Add(handles, key, handle);
            if (words.Count > 1 || IsTelling(key))
            {
                Add(whole, key, handle is null);
            }
        }

        foreach (var key in words.SelectMany(keys => keys).SelectMany(k => new[] { k, k.TrimEnd(Digits) }).Distinct().Where(k => IsTelling(k) && !except.Contains(k)))
        {
            learned.Add(key);
            Add(parts, key, handle is null);
        }

        return learned;
    }

    // "/anna%20berger" reads as a name in the address bar, also when it was encoded twice.
    private static string Decoded(string link)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            link = Uri.UnescapeDataString(link);
        }

        return NameFolding.Visible(link.Replace('+', ' '));
    }

    private bool Tells(string contact)
    {
        if (InsideLink.IsMatch(contact))
        {
            return true;
        }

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
            var key = words.Count == 0 ? null : Joined(words).FirstOrDefault(handles.ContainsKey);
            result.Append(key is null ? Someone : handles[key] ?? name);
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
            var (count, stays) = NameAt(words, keys, i);
            if (count > 0 && !stays)
            {
                result.Append(text, at, words[i].Start - at).Append(Someone);
                at = words[i + count - 1].End;
            }

            i += Math.Max(count, 1);
        }

        result.Append(text, at, text.Length - at);
    }

    // How many words from the i-th on are a name (0 for none), and whether it stays.
    private (int Words, bool Stays) NameAt(List<(string Text, int Start, int End)> words, List<IReadOnlyList<string>> keys, int i)
    {
        var longest = 1;
        while (longest < LongestName && i + longest < words.Count && words[i + longest].Start - words[i + longest - 1].End <= WidestGap)
        {
            longest++;
        }

        for (var count = longest; count > 1; count--)
        {
            if (Stays(whole, Joined(keys.GetRange(i, count))) is { } name)
            {
                return (count, name);
            }
        }

        // One word: a name run together, a one-word name, or a part of a name.
        var spellings = Spellings(keys[i]).Where(k => k.Length > 1).ToList();
        var (all, part) = (Stays(whole, spellings), Stays(parts, spellings));
        if (all is null && part is null)
        {
            return (0, true);
        }

        // "Anna B.": the initial goes with the name.
        var stays = all != false && part != false;
        var initial = !stays && longest > 1 && words[i + 1].Text.Length == 1 && char.IsUpper(words[i + 1].Text[0]);
        return (initial ? 2 : 1, stays);
    }
}
