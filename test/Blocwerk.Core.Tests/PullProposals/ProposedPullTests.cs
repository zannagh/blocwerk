// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallUndo;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>A suggested direction is never a set one, and a person's own direction ends it.</summary>
public sealed class ProposedPullTests
{
    private static readonly ShapePoint Down = new() { Dx = 0, Dy = 0.05 };

    [Fact]
    public void ASuggestion_IsNoDirection_ForAnybodyWhoAsksForOne()
    {
        var plain = Hold();
        var hold = Hold();
        Assert.True(hold.ProposePull(Down, 7));

        Assert.Null(hold.GetPull());
        Assert.Equal((0, 0.05), (hold.GetProposedPull()!.Dx, hold.GetProposedPull()!.Dy));
        Assert.Null(TrainingHoldMapper.ToLabel(hold, null).Pull);
        Assert.Equal(WallStateReader.Print(plain), WallStateReader.Print(hold));
    }

    [Fact]
    public void APersonsDirection_EndsTheSuggestion_AlsoWhenItIsTakenAwayAgain()
    {
        var hold = Hold();
        hold.ProposePull(Down, 7);
        hold.SetPull(new ShapePoint { Dx = 0.02, Dy = 0 });
        Assert.Null(hold.ProposedPullCertainty);
        Assert.False(hold.ProposePull(Down, 9));

        hold.SetPull(null);
        Assert.Null(hold.GetProposedPull());
    }

    [Fact]
    public void ASaveOfOtherFields_KeepsTheSuggestion()
    {
        var hold = Hold();
        hold.ProposePull(Down, 7);
        hold.SetPull(null);
        Assert.Equal(7, hold.Clone().ProposedPullCertainty);
        Assert.NotNull(hold.GetProposedPull());
    }

    [Fact]
    public void AMergeAndAnotherHoldInItsPlace_ForgetIt_AndLinkedHoldsDoNotGetIt()
    {
        var kept = Hold();
        kept.ProposePull(Down, 7);
        var linked = Hold();
        HoldPullConversion.CopyPull(kept, linked, null);
        Assert.Null(linked.ProposedPullDx);

        // What a person says about one of them, also that it has none, ends the suggestion on the other.
        linked.ProposePull(Down, 7);
        HoldPullConversion.CopyPull(Hold(), linked, null);
        Assert.Null(linked.ProposedPullDx);

        HoldMergeRules.MergeFlags(kept, Hold());
        Assert.Null(kept.ProposedPullDx);

        kept.ProposePull(Down, 7);
        kept.ForgetMountedHold();
        Assert.Null(kept.ProposedPullDx);
    }

    [Fact]
    public void OnTheNextPhoto_ItKeepsItsAngleInPixels()
    {
        var (from, to) = (Hold(), Hold());
        (from.WallPanelId, to.WallPanelId) = (Guid.NewGuid(), Guid.NewGuid());
        from.ProposePull(new ShapePoint { Dx = 0.03, Dy = 0.04 }, 5);
        HoldPullConversion.CopyProposedPull(from, to, new Dictionary<Guid, (int Width, int Height)>
        {
            [from.WallPanelId.Value] = (4000, 3000),
            [to.WallPanelId.Value] = (3000, 4000),
        });
        Assert.Equal(1, to.ProposedPullDy!.Value * 4000 / (to.ProposedPullDx!.Value * 3000), 6);
        Assert.Equal(5, to.ProposedPullCertainty);
    }

    private static Hold Hold() => new() { X = 0.5, Y = 0.5, Radius = 0.03 };
}
