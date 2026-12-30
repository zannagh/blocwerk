// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>One style or hold type as a filter knows it.</summary>
public sealed class SectionTagTests
{
    [Fact]
    public void OnlyWhatABoulderHas_IsOffered_StylesFirst_EachInItsOrder()
    {
        var gym = new SectionBoulderTags(BoulderStyle.Power, BoulderHoldType.Jug, [], []);
        var voted = new SectionBoulderTags(
            BoulderStyle.None,
            BoulderHoldType.None,
            [new SectionStyleCount(BoulderStyle.Dynamic, 2)],
            [new SectionHoldTypeCount(BoulderHoldType.HeelHook, 1)]);

        var offered = SectionTag.Offered([gym, null, voted]);

        Assert.Equal(["Dynamic", "Power", "Jug", "Heel hook"], offered.Select(t => t.Label));
        Assert.Equal(["dynamic", "power", "jug", "heel-hook"], offered.Select(t => t.Slug));
        Assert.Null(SectionTag.FromSlug("funky", offered));
    }

    [Fact]
    public void OnASectionsMap_WhatOnlyClimbersSay_IsPale_AndOnlyWhileTheFilterHasIt()
    {
        GymMapPoint[] shape = [new(0, 0), new(10, 0), new(10, 10), new(0, 10)];
        var id = Guid.NewGuid();
        var spot = new SectionSpot(new GymMapFloor(Guid.NewGuid(), "Hall", 10, 10, null, [], [new GymMapSection(id, "Cave", shape)], []), id);
        SectionBoulderView[] shown =
        [
            Boulder("gym", new SectionBoulderTags(BoulderStyle.Dynamic, BoulderHoldType.None, [], [])),
            Boulder("climbers", new SectionBoulderTags(BoulderStyle.None, BoulderHoldType.None, [new SectionStyleCount(BoulderStyle.Dynamic, 1)], [])),
        ];

        Assert.Equal([false, true], SectionDot.Of(shown, spot, new GradeReader(Font: true), like: new SectionTag(BoulderStyle.Dynamic, BoulderHoldType.None)).Select(d => d.Pale));
        Assert.Equal([false, false], SectionDot.Of(shown, spot, new GradeReader(Font: true)).Select(d => d.Pale));
    }

    [Fact]
    public void NoStyleIsAddressedLikeAHoldType() =>
        Assert.Equal(SectionTag.All.Count, SectionTag.All.Select(t => t.Slug).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    private static SectionBoulderView Boulder(string name, SectionBoulderTags tags) =>
        new(Guid.NewGuid(), name, null, "red", null, null, false, false, new SectionBoulderPlace(5, 5), tags);
}
