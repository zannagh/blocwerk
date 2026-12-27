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

            // The interactive guest pages' projection: wall data only, with no person on it but by a name.
            ["PublicGuestPage.Wall"] = "name, description, angle, border, segments, live holds and published boulders; no owner, member, token or setter id is filled",
            ["PublicGuestPage.PhotoSha"] = "the live photo's content hash, for its public asset address",
            ["PublicGuestPage.Panels"] = "live panels: position, generation and photo hash",
            ["PublicGuestPage.PhotoAspects"] = "width over height of the photos a guest is shown anyway, by panel or wall id",
            ["PublicGuestPage.Links"] = "same-hold pairs of live holds",
            ["PublicGuestPage.Styles"] = "the wall's style names",
            ["PublicGuestPage.HoldTypes"] = "the wall's hold type names",
            ["PublicGuestPage.Products"] = "catalogue products of live holds only",
            ["PublicGuestPage.Credits"] = "per boulder the setters as this visit shows them, else \"a setter\"; keyed by boulder, never by person",
            ["PublicGuestPage.Model"] = "the schematic 3D geometry; no scan, texture or splat",
            ["PublicGuestPage.Angles"] = "measured segment angles, computed from Wall",

            // The people a guest is shown: by name who shares their info, everybody else under this visit's made-up name.
            ["PublicGuestPage.People"] = "the sharing members and the activity below",
            ["PublicGuestPeople.Members"] = "names of the current members who share, by consent; no id, role or picture",
            ["PublicGuestPeople.Activity"] = "what members set, commented, uploaded or climbed on a published boulder",
            ["PublicGuestActivity.Type"] = "boulder created or revised, comment, beta video, climb; never an entry about a second person",
            ["PublicGuestActivity.On"] = "the day (UTC) of the entry or the climb, no time of day; a climb of someone who does not share only from the next day on",
            ["PublicGuestPage.Leaderboard"] = "entries above, only where the owner shows them to visitors; climbs until the last midnight (UTC)",
            ["PublicGuestPage.Stamp"] = "a hash of who set what, who is shown how, and what was removed or reported, for the watching page to compare",
            ["PublicGuestActivity.Person"] = "identity below",
            ["PublicGuestActivity.Tick"] = "tried, sent or flashed, on a climb",
            ["PublicGuestActivity.Boulder"] = "the name of a published boulder",
            ["PublicGuestActivity.Grade"] = "its grade",
            ["GuestIdentity.Name"] = "the name by consent, else this visit's made-up one",
            ["GuestIdentity.MadeUp"] = "flag: which of the two it is",
            ["GuestComment.Author"] = "identity above",
            ["GuestComment.Text"] = "the comment, cleaned of the names of people who are not shown by them",
            ["GuestComment.On"] = "the day (UTC) it was written, no time of day",

            // One boulder for a guest: what members left there, in the records above.
            ["PublicGuestBoulder.Comments"] = "comments of members who share, and of everybody else those since the guest view shows them; no id, no time of day",
            ["PublicGuestBoulder.Videos"] = "ready clips of sharing members",
            ["PublicGuestBoulder.Activity"] = "their entries on this boulder, as PublicGuestPeople.Activity",

            // The same for the app, which gets it as the records VisitorWireFieldsTests decides.
            ["PublicWallGlance.People"] = "the sharing members and the activity above",
            ["PublicWallGlance.Leaderboard"] = "entries above, only where the owner shows them to visitors",
            ["PublicWallGlance.View3D"] = "whether the wall has a 3D model to show",
        };
        var types = new[] { typeof(VisitorIdentity), typeof(PublicComment), typeof(PublicVideo), typeof(PublicLeaderboardEntry), typeof(PublicGuestPage), typeof(PublicGuestPeople), typeof(PublicGuestActivity), typeof(PublicGuestBoulder), typeof(PublicWallGlance), typeof(GuestIdentity), typeof(GuestComment) };

        // Every record of the namespace is either one a visit is sent (above) or one that stays on the server: a new
        // record fails here until it is put on one side.
        // (PublicWallChecklist and PublicWallState are the owner's "public wall" setting, never part of a visit.)
        // (PublicWallListItem and PublicWallListPage are the list of public walls: id, name and cover photo, no visit.)
        string[] serverOnly =
        [
            nameof(VisitorPerson), nameof(PublicSetterCredits), nameof(PublicWallChecklist), nameof(PublicWallState),
            nameof(PublicWallListItem), nameof(PublicWallListPage),

            // The gym a public wall is in: id and name of a gym that is not hidden, for the link to its public page.
            nameof(PublicWallGymView),

            // For the members of a public wall, in the app: names of their own walls.
            nameof(PublicWallNotice),

            // Who somebody really is, and what decides a page's stamp: read on the server, never handed to a component.
            nameof(GuestPerson), nameof(GuestWallState),

            // Which made-up names are given around a wall: the server draws from it and never hands it to a component.
            nameof(GuestNamePart),

            // The static pages' views: rendered as HTML on the server from the records above, never sent as data.
            nameof(PublicWallView), nameof(PublicBoulderView),

            // A gym's sections, boulders and map for somebody without an account: no visit and no person. PublicGymEndpointTests
            // holds the exact names of what is sent.
            nameof(PublicGym), nameof(PublicGymBoulder), nameof(PublicGymDetail), nameof(PublicGymList), nameof(PublicSection),
            nameof(PublicSectionBoulder), nameof(PublicMapBoulder),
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
        Assert.Equal(["GuestComment.On", "PublicGuestActivity.On"], fields.Where(f => f.PropertyType == typeof(DateOnly) || f.PropertyType == typeof(DateOnly?)).Select(f => f.Key).Order());
        Assert.DoesNotContain(fields, f => f.Key.Contains("UserId", StringComparison.Ordinal));
        Assert.Equal(["PublicComment.Id", "PublicVideo.Id"], fields.Where(f => f.PropertyType == typeof(Guid) || f.PropertyType == typeof(Guid?)).Select(f => f.Key).Order());
    }
}
