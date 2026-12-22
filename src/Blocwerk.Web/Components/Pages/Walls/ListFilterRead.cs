// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>One read of a wall's stored list filters.</summary>
/// <param name="WallId">The wall that is being opened.</param>
/// <param name="Restored">Whether the page came back from memory and keeps the filters it was left with.</param>
/// <param name="Cookie">The read.</param>
internal sealed record ListFilterRead(Guid WallId, bool Restored, Task<string?> Cookie);
