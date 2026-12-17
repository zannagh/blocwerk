// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;

namespace Blocwerk.Core.Access;

/// <summary>
/// The answer to "may this request read this wall, and as whom": the kind of grant, the wall it covers and the
/// document audience it reads as (null when the grant does not fix one).
/// </summary>
/// <param name="Kind">How the wall may be read.</param>
/// <param name="WallId">The wall the grant covers.</param>
/// <param name="Audience">The audience the grant reads as, when it fixes one.</param>
public readonly record struct WallReadGrant(WallReadGrantKind Kind, Guid WallId, DocumentAudience? Audience = null)
{
    /// <summary>True when the wall may be read at all.</summary>
    public bool IsGranted => Kind != WallReadGrantKind.None;

    /// <summary>The refusal for <paramref name="wallId"/>.</summary>
    /// <param name="wallId">The wall asked for.</param>
    /// <returns>A grant of kind <see cref="WallReadGrantKind.None"/>.</returns>
    public static WallReadGrant Denied(Guid wallId) => new(WallReadGrantKind.None, wallId);
}
