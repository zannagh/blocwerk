// <copyright file="HoldLinkDoublesTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.HoldLinks;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>Which holds the wall's repair card counts and the linking tool shows in red.</summary>
public class HoldLinkDoublesTests
{
    private readonly Guid p0 = Guid.NewGuid();
    private readonly Guid p1 = Guid.NewGuid();
    private readonly Guid p2 = Guid.NewGuid();

    [Fact]
    public void AHoldLinkedToTwoHoldsOfOnePhoto_IsADouble_ItsPartnersAreNot()
    {
        Guid a = Guid.NewGuid(), x = Guid.NewGuid(), y = Guid.NewGuid();
        var panelOf = new Dictionary<Guid, Guid> { [a] = p0, [x] = p1, [y] = p1 };

        var doubles = HoldLinkDoubles.Find([new HoldLinkPair(a, x), new HoldLinkPair(y, a)], panelOf);

        Assert.Equal(a, Assert.Single(doubles));
    }

    [Fact]
    public void OneLinkToEachOfTwoPhotos_IsFine()
    {
        Guid a = Guid.NewGuid(), x = Guid.NewGuid(), z = Guid.NewGuid();
        var panelOf = new Dictionary<Guid, Guid> { [a] = p0, [x] = p1, [z] = p2 };

        Assert.Empty(HoldLinkDoubles.Find([new HoldLinkPair(a, x), new HoldLinkPair(a, z)], panelOf));
    }

    [Fact]
    public void LinksToHoldsWithoutAPhoto_AreLeftOut()
    {
        Guid a = Guid.NewGuid(), x = Guid.NewGuid(), gone = Guid.NewGuid();
        var panelOf = new Dictionary<Guid, Guid> { [a] = p0, [x] = p1 };

        Assert.Empty(HoldLinkDoubles.Find([new HoldLinkPair(a, x), new HoldLinkPair(a, gone)], panelOf));
    }
}
