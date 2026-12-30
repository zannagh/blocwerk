// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What happened to each hold, and which labels count as checked, on a 1000 x 1000 photo.</summary>
public sealed class BundleLabelsTests
{
    private static readonly BundleGeometry Geometry = new(1000, 1000);
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly TrainingLabels Proposal = new() { Holds = [Hold(A, 0.3, 0.3), Hold(B, 0.6, 0.6)] };

    [Theory]
    [InlineData(0.3, 0.3, null, BundleOrigins.Accepted)]
    [InlineData(0.3015, 0.3, null, BundleOrigins.Accepted)]
    [InlineData(0.31, 0.3, null, BundleOrigins.Moved)]
    [InlineData(0.3, 0.3, "red", BundleOrigins.Relabelled)]
    public void ASingleProposal_IsAcceptedMovedOrRelabelled(double x, double y, string? color, string expected)
    {
        var draft = new TrainingLabels { Holds = [Hold(A, x, y) with { Color = color }] };

        Assert.Equal([expected], Actions(draft)[A]);
    }

    [Fact]
    public void AReshapedHold_SaysSo_ButAMoveAloneIsNotAReshape()
    {
        var reshaped = new TrainingLabels { Holds = [Hold(A, 0.3, 0.3) with { Shape = TrainingLabelSamples.Square(0.04) }] };
        var moved = new TrainingLabels { Holds = [Hold(A, 0.35, 0.3)] };

        Assert.Contains(BundleOrigins.Reshaped, Actions(reshaped)[A]);
        Assert.DoesNotContain(BundleOrigins.Reshaped, Actions(moved)[A]);
    }

    [Fact]
    public void AddedMergedSplitAndDeleted_AreAllNamed()
    {
        var added = Guid.NewGuid();
        var part = Guid.NewGuid();
        var draft = new TrainingLabels
        {
            Holds = [Hold(A, 0.3, 0.3) with { Origins = [A, B] }, Hold(part, 0.32, 0.3) with { Origins = [A] }, Hold(added, 0.9, 0.9)],
        };

        var actions = Actions(draft);

        Assert.Contains(BundleOrigins.Merged, actions[A]);
        Assert.Contains(BundleOrigins.Split, actions[part]);
        Assert.Equal([BundleOrigins.Added], actions[added]);
        Assert.Empty(new BundleOrigins(Proposal, draft, Geometry).Rejected());

        var deleted = new TrainingLabels { Holds = [Hold(A, 0.3, 0.3)] };
        Assert.Equal([B], new BundleOrigins(Proposal, deleted, Geometry).Rejected().Select(h => h.Id));
    }

    [Fact]
    public void TheCheckedRule_RowByRow()
    {
        var ignore = Area(TrainingAreaKind.Ignore, 0.5, 0.5, 0.7, 0.7) with { Reason = TrainingIgnoreReason.Person };
        var checkedArea = Area(TrainingAreaKind.Checked, 0.2, 0.2, 0.4, 0.4);
        var untouched = Hold(B, 0.6, 0.6);

        // Whole image checked: every hold outside the ignored parts.
        var whole = new TrainingLabels { Holds = [Hold(A, 0.3, 0.3), untouched], Areas = [ignore], WholeImageChecked = true };
        Assert.Equal(BundleCheckedRule.WholeImage, Rule(whole, A));
        Assert.Null(Rule(whole, B));

        // In a checked area: yes; once it needs checking again: no.
        Assert.Equal(BundleCheckedRule.Area, Rule(new TrainingLabels { Holds = [Hold(A, 0.3, 0.3)], Areas = [checkedArea] }, A));
        Assert.Null(Rule(new TrainingLabels { Holds = [Hold(A, 0.3, 0.3)], Areas = [checkedArea with { NeedsCheck = true }] }, A));

        // Edited by the person: that hold. Untouched, nothing said: no.
        var edited = new TrainingLabels { Holds = [Hold(A, 0.35, 0.3), untouched] };
        Assert.Equal(BundleCheckedRule.Edited, Rule(edited, A));
        Assert.Null(Rule(edited, B));

        // Said to be right as it is: that hold, unless it lies in an ignored part. An edit counts as one all the same.
        var right = new TrainingLabels { Holds = [Hold(A, 0.3, 0.3) with { SaidRight = true }, untouched with { SaidRight = true }], Areas = [ignore] };
        Assert.Equal(BundleCheckedRule.Right, Rule(right, A));
        Assert.Null(Rule(right, B));
        Assert.Equal(BundleCheckedRule.Edited, Rule(new TrainingLabels { Holds = [Hold(A, 0.35, 0.3) with { SaidRight = true }] }, A));
    }

    [Fact]
    public void Coordinates_ArePixelsOfTheImage()
    {
        var (holds, areas, _) = BundleLabels.Build(
            new TrainingLabels { Holds = [Hold(A, 0.5, 0.25)], Areas = [Area(TrainingAreaKind.Volume, 0.1, 0.1, 0.2, 0.3)] },
            Proposal,
            new BundleGeometry(2000, 1000));

        var box = holds.Single().Box;
        Assert.Equal(1000, box[0] + (box[2] / 2), 0);
        Assert.Equal(250, box[1] + (box[3] / 2), 0);
        Assert.Equal((200d, 100d), (areas.Single().Outline[0][0], areas.Single().Outline[0][1]));
    }

    private static Dictionary<Guid, IReadOnlyList<string>> Actions(TrainingLabels draft)
    {
        var origins = new BundleOrigins(Proposal, draft, Geometry);
        return draft.Holds.ToDictionary(h => h.Id, origins.Actions);
    }

    private static string? Rule(TrainingLabels draft, Guid id)
    {
        var hold = draft.Holds.Single(h => h.Id == id);
        return BundleCheckedRule.For(hold, new BundleOrigins(Proposal, draft, Geometry).Actions(hold), draft);
    }

    private static TrainingHold Hold(Guid id, double x, double y) => new()
    {
        Id = id, X = x, Y = y, Radius = 0.02, OutlineSource = HoldOutlineSource.AutoCircle, Category = HoldCategory.Hand, Confidence = 0.9,
    };

    private static TrainingArea Area(TrainingAreaKind kind, double x0, double y0, double x1, double y1) =>
        new() { Id = Guid.NewGuid(), Kind = kind, Points = TrainingArea.Box(x0, y0, x1, y1) };
}
