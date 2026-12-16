// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Demo;

/// <summary>One copied name or photo on the app admin's look-over list of a demo wall.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Original">The name as the source shows it, or the source photo's hash in hex.</param>
/// <param name="Replacement">The admin's rename, or null.</param>
/// <param name="Photo">The admin's choice for a photo; <see cref="DemoPhotoChoice.Keep"/> for a name.</param>
/// <param name="Place">Where a photo is, such as "Panel 2, 1"; null for a name.</param>
/// <param name="DemoPanelId">The demo panel at that place; null for a name or the wall's photo.</param>
/// <param name="EarlierSha">
/// For a panel photo: the hash (hex) of the cell's earlier photo, the one <see cref="DemoPhotoChoice.EarlierPhoto"/> shows,
/// so the admin sees it before choosing it; null when there is none.
/// </param>
/// <param name="New">A photo the admin has not looked over yet: the demo leaves it out until they save a choice.</param>
public sealed record DemoLookOverItem(
    DemoLookOverKind Kind, string Original, string? Replacement, DemoPhotoChoice Photo, string? Place, Guid? DemoPanelId,
    string? EarlierSha = null,
    bool New = false);
