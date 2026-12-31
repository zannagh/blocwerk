// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// Limits on creating home walls (a gym's walls do not count, app admins have no limit), bound from the <c>Walls</c> configuration section (env <c>WALLS__MAXOWNEDPERUSER</c>).
/// Applied by <see cref="WallService.CreateWallAsync"/>, so the web create page and the companion app share them.
/// </summary>
public sealed class WallCreationOptions
{
    /// <summary>The configuration section name.</summary>
    public const string Section = "Walls";

    /// <summary>
    /// The home walls one account may own at once without asking; 0 or less turns the cap off. Default 2. Whoever has more
    /// keeps them; an approved request allows one more.
    /// </summary>
    public int MaxOwnedPerUser { get; set; } = 2;
}
