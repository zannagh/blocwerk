// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one place that compares a share token with a wall's. Every read that a share token opens asks here, so a
/// change to how a wall may be read (a new kind of grant) is made once. A null or empty token opens nothing: without that
/// check the comparison would compile to <c>ShareToken IS NULL</c> and match every wall that has no share link. Nothing here changes a context's filter or user:
/// the caller sets those as it did before.
/// </summary>
public static class WallReadGrants
{
    /// <summary>The walls whose share token is <paramref name="shareToken"/>.</summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <param name="shareToken">The token presented.</param>
    /// <returns>The matching walls.</returns>
    public static IQueryable<Wall> SharedWith(this IQueryable<Wall> walls, string? shareToken) =>
        string.IsNullOrEmpty(shareToken) ? walls.Where(_ => false) : walls.Where(w => w.ShareToken == shareToken);

    /// <summary>The wall <paramref name="wallId"/>, only when its share token is <paramref name="shareToken"/>.</summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <param name="wallId">The wall asked for.</param>
    /// <param name="shareToken">The token presented.</param>
    /// <returns>The matching wall, or none.</returns>
    public static IQueryable<Wall> SharedWith(this IQueryable<Wall> walls, Guid wallId, string? shareToken) =>
        string.IsNullOrEmpty(shareToken) ? walls.Where(_ => false) : walls.Where(w => w.Id == wallId && w.ShareToken == shareToken);

    /// <summary>The published boulders of a wall whose share token is <paramref name="shareToken"/>.</summary>
    /// <param name="boulders">The boulders to narrow.</param>
    /// <param name="shareToken">The token presented.</param>
    /// <returns>The matching, non-draft boulders.</returns>
    public static IQueryable<Boulder> OnSharedWall(this IQueryable<Boulder> boulders, string? shareToken) =>
        string.IsNullOrEmpty(shareToken) ? boulders.Where(_ => false) : boulders.Where(b => b.Wall.ShareToken == shareToken && !b.IsDraft);

    /// <summary>
    /// The clips of published boulders of a wall whose share token is <paramref name="shareToken"/>, as far as a stranger may
    /// have them (<see cref="BetaVideoGrants.ForStrangers"/>).
    /// </summary>
    /// <param name="videos">The clips to narrow.</param>
    /// <param name="shareToken">The token presented.</param>
    /// <returns>The matching clips.</returns>
    public static IQueryable<BetaVideo> OnSharedWall(this IQueryable<BetaVideo> videos, string? shareToken) =>
        string.IsNullOrEmpty(shareToken) ? videos.Where(_ => false) : videos.ForStrangers().Where(v => v.Boulder.Wall.ShareToken == shareToken && !v.Boulder.IsDraft);

    /// <summary>Whether <paramref name="shareToken"/> opens <paramref name="wallId"/> to read.</summary>
    /// <param name="walls">The walls to look in (a context's set, with whatever filter the caller wants).</param>
    /// <param name="wallId">The wall asked for.</param>
    /// <param name="shareToken">The token presented.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A share-token grant when it does, otherwise a refusal.</returns>
    public static async Task<WallReadGrant> ForShareTokenAsync(
        IQueryable<Wall> walls, Guid wallId, string? shareToken, CancellationToken ct = default) =>
        !string.IsNullOrEmpty(shareToken) && await walls.SharedWith(wallId, shareToken).AnyAsync(ct)
            ? new WallReadGrant(WallReadGrantKind.ShareToken, wallId, DocumentAudience.Outsider)
            : WallReadGrant.Denied(wallId);
}
