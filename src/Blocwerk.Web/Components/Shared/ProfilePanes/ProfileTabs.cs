// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>Which profile screens a member is offered. A screen that is not offered cannot be opened by URL either.</summary>
public static class ProfileTabs
{
    /// <summary>The tab bar, in order. TopLogger is offered only to remove what the former import stored.</summary>
    public static IReadOnlyList<ProfileTab> For(bool topLoggerStored) =>
        topLoggerStored
            ? [ProfileTab.App, ProfileTab.Account, ProfileTab.TopLogger]
            : [ProfileTab.App, ProfileTab.Account];

    /// <summary>The offered tab <paramref name="value"/> names, or null.</summary>
    public static ProfileTab? Parse(string? value, IReadOnlyList<ProfileTab> offered) =>
        Enum.TryParse<ProfileTab>(value, ignoreCase: true, out var tab) && offered.Contains(tab)
            ? tab
            : null;
}
