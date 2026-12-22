// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Public;

/// <summary>The people around one wall as one visit shows them. It holds user ids and stays on the server.</summary>
/// <param name="shown">Per person who is shown, how.</param>
/// <param name="people">Everybody whose name could stand in a comment, shown or not.</param>
public sealed class GuestCast(IReadOnlyDictionary<Guid, GuestIdentity> shown, IReadOnlyList<GuestPerson> people)
{
    private readonly GuestTextCleaner cleaner = new(shown, people);

    /// <summary>Gets nobody.</summary>
    public static GuestCast Empty { get; } = new(new Dictionary<Guid, GuestIdentity>(), []);

    /// <summary>The people of a page that shows no made-up names: whoever does not share is "someone" in its texts.</summary>
    /// <param name="people">The people around one wall.</param>
    /// <returns>The people who share, as themselves.</returns>
    public static GuestCast OnlyNamed(IReadOnlyList<GuestPerson> people) => new(
        people.Where(p => p.Showing == GuestShowing.AsThemselves && !string.IsNullOrWhiteSpace(p.Name))
            .ToDictionary(p => p.Id, p => new GuestIdentity(p.Name.Trim(), MadeUp: false)),
        people);

    /// <summary>Gets the ids of the people shown as themselves.</summary>
    public Guid[] Named { get; } = shown.Where(s => !s.Value.MadeUp).Select(s => s.Key).ToArray();

    /// <summary>Gets the ids of the people shown under a made-up name.</summary>
    public Guid[] MadeUp { get; } = shown.Where(s => s.Value.MadeUp).Select(s => s.Key).ToArray();

    /// <summary>The person as this visit shows them, or null.</summary>
    /// <param name="userId">The person.</param>
    /// <returns>The identity.</returns>
    public GuestIdentity? Of(Guid userId) => shown.GetValueOrDefault(userId);

    /// <summary>What a guest reads of a comment.</summary>
    /// <param name="text">The comment as written.</param>
    /// <param name="author">Its author.</param>
    /// <returns>The text without anybody's name who is not shown by it, without mail addresses and phone numbers.</returns>
    public string Clean(string text, GuestIdentity author) => cleaner.Clean(text, author.MadeUp);

    /// <summary>The byline of a boulder: the people credited, and "a setter" for all who are not shown.</summary>
    /// <param name="setters">The people credited.</param>
    /// <returns>The byline.</returns>
    public string Byline(IReadOnlyList<Guid> setters)
    {
        var names = setters.Select(Of).OfType<GuestIdentity>().Select(i => i.Name).ToList();
        if (names.Count < setters.Count)
        {
            names.Add(DocumentAudiences.PublicByline);
        }

        return BoulderSetterNames.Format(names);
    }
}
