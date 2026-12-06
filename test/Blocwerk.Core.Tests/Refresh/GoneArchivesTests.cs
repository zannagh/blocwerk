// <copyright file="GoneArchivesTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Web.Components.Shared.Refresh.Review;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// "Gone" on a hold says how many boulders go to the archive, and the archive lists the latest archived first so they
/// are easy to find and revise back.
/// </summary>
public class GoneArchivesTests
{
    [Theory]
    [InlineData(0, "Gone")]
    [InlineData(1, "Gone (1 boulder goes to the archive)")]
    [InlineData(2, "Gone (2 boulders go to the archive)")]
    public void TheGoneAnswer_SaysHowManyBouldersGoToTheArchive(int boulders, string label)
    {
        var item = new ReviewItem(
            "k-x", ReviewGroup.NotFound, null, Guid.NewGuid(), null, "wood", Enumerable.Range(0, boulders).Select(i => $"B{i}").ToList(),
            null, null, [ReviewAnswer.StillThere, ReviewAnswer.Gone], ReviewAnswer.StillThere, null, null, false);

        Assert.Equal(label, ReviewCopy.Answer(item, ReviewAnswer.Gone));
    }

    [Fact]
    public void TheArchive_ListsTheLatestArchivedFirst_KeepingTheChosenSortWithin()
    {
        (string Name, int Generation)[] rows = [("A old", 3), ("B new", 7), ("C old", 3), ("D new", 7)];

        Assert.Equal(["B new", "D new", "A old", "C old"], ArchiveOrder.LatestFirst(rows, r => r.Generation).Select(r => r.Name));
    }
}
