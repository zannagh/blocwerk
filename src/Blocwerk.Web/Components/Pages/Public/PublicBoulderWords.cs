// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>What stands under a boulder's name on the public pages of a gym.</summary>
internal static class PublicBoulderWords
{
    /// <summary>The colour in words unless the boulder is called by it, the day it was set and its rule.</summary>
    public static string Meta(PublicSectionBoulder boulder)
    {
        var color = boulder.HoldColor is { } key ? SectionColors.Name(key) : null;
        var set = boulder.SetOn is { } day ? $"Set {SectionPage.Day(day)}" : null;
        return string.Join(" · ", new[] { color == boulder.Name ? null : color, set, boulder.Rule }.Where(t => !string.IsNullOrEmpty(t)));
    }
}
