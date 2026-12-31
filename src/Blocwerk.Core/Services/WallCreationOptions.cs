// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// Limits on creating walls, a person's own and those in gyms counted apart (app admins have no limit), bound from the <c>Walls</c> configuration section (env <c>WALLS__MAXOWNEDPERUSER</c>).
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

    /// <summary>The walls inside gyms one account may own at once; 0 or less turns the cap off. Default 20.</summary>
    public int MaxInGymsPerUser { get; set; } = 20;
}
