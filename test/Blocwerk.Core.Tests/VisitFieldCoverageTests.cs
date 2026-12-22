// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every record and field a visit to a public wall is sent is decided here: a new record in the namespace, or a new
/// field on one that is sent, fails until someone says what it is.
/// </summary>
public sealed class VisitFieldCoverageTests
{
    [Fact]
    public void EveryFieldAVisitIsSent_IsDecided_AndNoneIsATimeOfATickOrAUserId()
    {
        // Type.Property -> what it is. A field added to one of these records fails here until someone decides it.
        var decided = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["VisitorIdentity.Name"] = "the name by consent, else the visit's pseudonym",
            ["VisitorIdentity.Hidden"] = "the pill",
            ["VisitorIdentity.AvatarHandle"] = "opaque per visit",
            ["PublicComment.Author"] = "identity",
            ["PublicComment.Id"] = "whole comments only",
            ["PublicComment.Text"] = "whole comments only",
            ["PublicComment.At"] = "whole comments only: the time of a comment someone shares, never of a tick",
            ["PublicComment.Skeleton"] = "one of three widths",
            ["PublicVideo.Id"] = "clips of people who share only",
            ["PublicVideo.Author"] = "identity",
            ["PublicVideo.HasThumbnail"] = "flag",
            ["PublicLeaderboardEntry.Name"] = "identity",
            ["PublicLeaderboardEntry.Hidden"] = "the pill",
            ["PublicLeaderboardEntry.AvatarHandle"] = "opaque per visit",
            ["PublicLeaderboardEntry.HardestSendGrade"] = "aggregate",
            ["PublicLeaderboardEntry.HardestSendScore"] = "aggregate",
            ["PublicLeaderboardEntry.Score"] = "aggregate",

            // The interactive guest pages' projection: wall data only, with no person on it but a byline.
            ["PublicGuestPage.Wall"] = "name, description, angle, border, segments, live holds and published boulders; no owner, member, token or setter id is filled",
            ["PublicGuestPage.PhotoSha"] = "the live photo's content hash, for its public asset address",
            ["PublicGuestPage.Panels"] = "live panels: position, generation and photo hash",
            ["PublicGuestPage.Links"] = "same-hold pairs of live holds",
            ["PublicGuestPage.Styles"] = "the wall's style names",
            ["PublicGuestPage.HoldTypes"] = "the wall's hold type names",
            ["PublicGuestPage.Products"] = "catalogue products of live holds only",
            ["PublicGuestPage.Credits"] = "per boulder the byline by consent, else \"a setter\"; keyed by boulder, never by person",
            ["PublicGuestPage.Model"] = "the schematic 3D geometry; no scan, texture or splat",
            ["PublicGuestPage.Angles"] = "measured segment angles, computed from Wall",

            // The members a guest is shown as themselves: those who share their info, by name only. Nobody else is read.
            ["PublicGuestPage.People"] = "the sharing members below; everybody else is a made-up row the page draws",
            ["PublicGuestPeople.Members"] = "names of the current members who share, by consent; no id, role or picture",
            ["PublicGuestPeople.Activity"] = "what those members set, commented or uploaded on a published boulder",
            ["PublicGuestActivity.Type"] = "boulder created or revised, comment, beta video; never an attempt or an entry about a second person",
            ["PublicGuestActivity.On"] = "the day (UTC) of that entry of someone who shares; no time of day, never of a tick",
            ["PublicGuestPage.Stamp"] = "a hash of the bylines and the sharing members' names, for the watching page to compare",
            ["PublicGuestActivity.Name"] = "the name by consent",
            ["GuestIdentity.Name"] = "the name by consent, else this visit's made-up one",
            ["GuestIdentity.MadeUp"] = "flag: which of the two it is",

            // One boulder for a guest: what members who share left there, in the records above; nobody else is read.
            ["PublicGuestBoulder.Comments"] = "whole comments of sharing members: name and text, no id, no time, never a skeleton",
            ["PublicGuestBoulder.Videos"] = "ready clips of sharing members",
            ["PublicGuestBoulder.Activity"] = "their entries on this boulder, as PublicGuestPeople.Activity",
        };
        var types = new[] { typeof(VisitorIdentity), typeof(PublicComment), typeof(PublicVideo), typeof(PublicLeaderboardEntry), typeof(PublicGuestPage), typeof(PublicGuestPeople), typeof(PublicGuestActivity), typeof(PublicGuestBoulder), typeof(GuestIdentity) };

        // Every record of the namespace is either one a visit is sent (above) or one that stays on the server: a new
        // record fails here until it is put on one side.
        // (PublicWallChecklist and PublicWallState are the owner's "public wall" setting, never part of a visit.)
        // (PublicWallListItem and PublicWallListPage are the list of public walls: id, name and cover photo, no visit.)
        string[] serverOnly =
        [
            nameof(VisitorPerson), nameof(PublicSetterCredits), nameof(PublicWallChecklist), nameof(PublicWallState),
            nameof(PublicWallListItem), nameof(PublicWallListPage),

            // Who somebody really is: read on the server, never handed to a component.
            nameof(GuestPerson),

            // The static pages' views: rendered as HTML on the server from the records above, never sent as data.
            nameof(PublicWallView), nameof(PublicBoulderView),
        ];
        var records = typeof(VisitorIdentity).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(VisitorIdentity).Namespace && t.IsPublic && t.GetMethod("<Clone>$") is not null)
            .Select(t => t.Name);
        Assert.Equal(types.Select(t => t.Name).Concat(serverOnly).Order(), records.Order());
        var fields = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => (Key: $"{t.Name}.{p.Name}", p.PropertyType)))
            .Where(f => f.Key.Split('.')[1] != "EqualityContract")
            .ToList();

        Assert.Equal(decided.Keys.Order(), fields.Select(f => f.Key).Order());
        Assert.Equal(
            ["PublicComment.At"],
            fields.Where(f => f.PropertyType == typeof(DateTimeOffset) || f.PropertyType == typeof(DateTimeOffset?) || f.PropertyType == typeof(DateTime)).Select(f => f.Key));
        Assert.Equal(["PublicGuestActivity.On"], fields.Where(f => f.PropertyType == typeof(DateOnly) || f.PropertyType == typeof(DateOnly?)).Select(f => f.Key));
        Assert.DoesNotContain(fields, f => f.Key.Contains("UserId", StringComparison.Ordinal));
        Assert.Equal(["PublicComment.Id", "PublicVideo.Id"], fields.Where(f => f.PropertyType == typeof(Guid) || f.PropertyType == typeof(Guid?)).Select(f => f.Key).Order());
    }
}
