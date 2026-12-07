// <copyright file="HoldProposalRetirementTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>Pending proposals stay tidy: a superseded model's unseen ones and same-spot twins are retired.</summary>
public sealed class HoldProposalRetirementTests
{
    private static readonly Guid Model = Guid.NewGuid();
    private static readonly Guid OldModel = Guid.NewGuid();

    [Fact]
    public void ANewPass_KeepsTheStrongerOfTwoOnOneSpot_AndRetiresEveryPendingProposalOfASupersededModel()
    {
        var oldUnseen = Pending(500, 0, OldModel);
        var oldOnASpot = Pending(3, 0, OldModel);
        var strong = Pending(1000, 0, Model, views: 5);
        var weak = Pending(1010, 0, Model, views: 2);
        var fresh = Pending(0, 0, Model);

        var retired = HoldProposalRetirement.Plan([oldUnseen, oldOnASpot, strong, weak, fresh], Model);

        Assert.Equal([weak, oldUnseen, oldOnASpot], retired);
    }

    private static HoldProposal Pending(double x, double y, Guid model, int views = 3) => new()
    {
        WallId = Guid.NewGuid(), GeometryModelId = model, FacetId = "f", BestPhoto = "p", X = x, Y = y, SizeMm = 40, Views = views,
        Status = HoldProposalStatus.Pending,
    };
}
