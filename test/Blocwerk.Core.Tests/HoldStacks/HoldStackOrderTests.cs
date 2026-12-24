// <copyright file="HoldStackOrderTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldStacks;

namespace Blocwerk.Core.Tests.HoldStacks;

/// <summary>What is in front of what, from "hold to the hold it sits on".</summary>
public class HoldStackOrderTests
{
    private static readonly Guid Volume = Guid.NewGuid();
    private static readonly Guid Plate = Guid.NewGuid();
    private static readonly Guid Screw = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static Dictionary<Guid, Guid?> Chain => new() { [Screw] = Plate, [Other] = null, [Plate] = Volume, [Volume] = null };

    [Fact]
    public void BelowAndAbove_FollowTheChainAtEveryDepth()
    {
        Assert.Equal([Plate, Volume], HoldStackOrder.Below(Chain, Screw));
        Assert.Empty(HoldStackOrder.Below(Chain, Volume));
        Assert.Equal([Screw, Plate], HoldStackOrder.Above(Chain, Volume));
        Assert.Empty(HoldStackOrder.Above(Chain, Screw));
    }

    [Fact]
    public void BackToFront_DrawsTheLargerFirst_WhateverTheOrderTheyWereReadIn()
    {
        (Guid, Guid?, double) small = (Screw, null, 1), large = (Volume, null, 9), middle = (Plate, null, 4);

        Assert.Equal([Volume, Plate, Screw], Order(small, large, middle));
        Assert.Equal([Volume, Plate, Screw], Order(middle, large, small));
    }

    [Fact]
    public void BackToFront_TwoOfOneSize_GoById()
    {
        Guid first = new(1, 0, 0, new byte[8]), second = new(2, 0, 0, new byte[8]);

        Assert.Equal([first, second], Order((first, null, 1), (second, null, 1)));
        Assert.Equal([first, second], Order((second, null, 1), (first, null, 1)));
    }

    [Fact]
    public void BackToFront_DrawsEveryBaseBeforeWhatSitsOnIt_AlsoASmallerOne()
    {
        Assert.Equal([Volume, Plate, Screw], Order((Screw, Plate, 1), (Plate, Volume, 4), (Volume, null, 9)));
        Assert.Equal([Volume, Plate, Screw], Order((Screw, Plate, 9), (Plate, Volume, 4), (Volume, null, 1)));
    }

    [Fact]
    public void BackToFront_ASmallHoldBesideAStack_IsNotUnderTheStackedOne()
    {
        Assert.Equal([Volume, Plate, Other], Order((Other, null, 1), (Plate, Volume, 4), (Volume, null, 9)));
    }

    [Fact]
    public void BoxArea_IsTheBoxAroundTheOutline_OrAroundTheCircle()
    {
        List<ShapePoint> outline = [new() { Dx = -0.01, Dy = 0 }, new() { Dx = 0.03, Dy = 0.01 }, new() { Dx = 0, Dy = -0.01 }];

        Assert.Equal(0.0008, HoldBoxArea.Of(new Hold { Radius = 0.5, ShapePoints = outline }), 9);
        Assert.Equal(0.0016, HoldBoxArea.Of(new Hold { Radius = 0.02 }), 9);
        Assert.Equal(0.0016, HoldBoxArea.Of(new Hold { Radius = 0.02, ShapePoints = [new()] }), 9);
    }

    [Fact]
    public void ALoop_IsRefused_AndOneInTheDataNeverHangs()
    {
        Assert.True(HoldStackOrder.WouldLoop(Chain, Volume, Volume));
        Assert.True(HoldStackOrder.WouldLoop(Chain, Volume, Screw));
        Assert.False(HoldStackOrder.WouldLoop(Chain, Other, Screw));

        var loop = new Dictionary<Guid, Guid?> { [Volume] = Plate, [Plate] = Volume, [Screw] = Guid.NewGuid() };
        Assert.Equal([Plate], HoldStackOrder.Below(loop, Volume));
        Assert.Empty(HoldStackOrder.Below(loop, Screw));
        Assert.Equal(3, HoldStackOrder.BackToFront(loop.Keys, id => id, id => loop[id], _ => 1).Count);
    }

    private static IEnumerable<Guid> Order(params (Guid Id, Guid? On, double Size)[] holds) =>
        HoldStackOrder.BackToFront(holds, h => h.Id, h => h.On, h => h.Size).Select(h => h.Id);
}
