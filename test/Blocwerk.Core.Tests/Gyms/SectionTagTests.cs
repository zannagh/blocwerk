// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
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
    public void NoStyleIsAddressedLikeAHoldType() =>
        Assert.Equal(SectionTag.All.Count, SectionTag.All.Select(t => t.Slug).Distinct(StringComparer.OrdinalIgnoreCase).Count());
}
