// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests;

/// <summary>The bulk writes of deleting a gym, for <see cref="FeedBulkSites"/>.</summary>
internal static class GymRemovalFeedSites
{
    private const string Folder = "Blocwerk.Core/Gyms/Removal/";

    // The gym was hidden first, so its sections were closed to climbers and every role goes here: nobody can open what
    // these rows belonged to, and a device that asks for it is told it isn't there.
    private const string Gone = "a deleted gym's section: hidden before, and open to nobody after";

    public static IEnumerable<FeedBulkSite> All() =>
    [
        new(Folder + "GymRemoval.cs", typeof(Wall), 1, FeedBulkHandling.Rows, "walls leaving a deleted gym: wall.updated in the deletion's transaction"),
        new(Folder + "GymRemoval.cs", typeof(WallVisitLink), 1, FeedBulkHandling.Rows, "a leaving wall's visit links: wall.updated in the same transaction"),
        Excluded("GymRemovalBoulders.cs", typeof(Boulder), 4),
        .. new[]
        {
            typeof(BoulderComment), typeof(BoulderFavorite), typeof(BoulderHold), typeof(BoulderHoldMove), typeof(BoulderProject),
            typeof(BoulderRating), typeof(BoulderSetter), typeof(BoulderStyleVote), typeof(GradeDiscussion), typeof(GradeDiscussionMessage),
            typeof(GradeProposal), typeof(GradeVote),
        }.Select(t => Excluded("GymRemovalBoulders.cs", t, 1)),
        Excluded("GymRemovalRows.cs", typeof(ContentReport), 1),
        .. new[]
        {
            typeof(ActivityLogEntry), typeof(ContentReport), typeof(Hold), typeof(HoldGenerationLink), typeof(HoldLink), typeof(HoldProductModel),
            typeof(SectionResetPlan), typeof(WallHoldProduct), typeof(WallImage), typeof(WallMember), typeof(WallPanel),
        }.Select(t => Excluded("GymRemovalSections.cs", t, 1)),
        Excluded("GymRemovalSections.cs", typeof(Wall), 3),
    ];

    private static FeedBulkSite Excluded(string file, Type entity, int count) => new(Folder + file, entity, count, FeedBulkHandling.Excluded, Gone);
}
