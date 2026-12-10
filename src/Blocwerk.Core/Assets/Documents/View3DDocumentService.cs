// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Assets.Documents;

/// <summary>
/// Serves <c>GET /api/walls/{wallId}/d/view3d/{sha}</c> (design §6.5): the grant is <see cref="AssetAccessGate"/>'s, the
/// very gate of the <c>/a/</c> routes and the manifest; the bytes come from <see cref="View3DDocumentStore"/>, or, after a
/// restart, from a rebuild of the view as this caller may see it.
/// </summary>
/// <remarks>
/// <para>
/// A rebuilt document is served only when it hashes to the requested sha; anything else is the route's bare 404, and the
/// page falls back to the view over interop. One rebuild per wall runs at a time and at most once per
/// <see cref="View3DDocumentStore.RebuildWindow"/>, whatever the boulder hint, so a share link cannot turn random shas or
/// boulder ids into builds.
/// </para>
/// <para>
/// The document is wall-level (no boulder, no viewer, no token; <see cref="View3DDocument"/>), so it is of the kiosk class:
/// a tablet that may cache its wall gets it cacheable. A kiosk session that may not (<see cref="KioskCacheRules"/>) gets it
/// <c>no-store</c>, and so does a visitor (a visitor link, or the 3D view the app opens), whose access ends with the visit.
/// </para>
/// </remarks>
public sealed class View3DDocumentService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IWall3DViewService views,
    View3DDocumentStore store,
    TimeProvider timeProvider,
    ILogger<View3DDocumentService> logger,
    IKioskContext? kioskContext = null,
    IKioskKeyValidator? kioskKeys = null)
{
    /// <summary>The document, or null for every refusal alike (the route's 404).</summary>
    /// <param name="wallId">The wall in the route.</param>
    /// <param name="sha">The sha in the route.</param>
    /// <param name="shareToken">The share token, for a share link.</param>
    /// <param name="boulderId">The boulder page the document was derived from, used only to rebuild it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The document and its cache policy, or null.</returns>
    public async Task<ServedView3DDocument?> GetAsync(Guid wallId, string sha, string? shareToken, Guid? boulderId, CancellationToken ct)
    {
        if (!AssetUrls.IsSha(sha) || await AccessAsync(wallId, shareToken, ct) == AssetAccess.None)
        {
            return null;
        }

        // A visitor (a visitor link, or the 3D view the app opens) holds the wall only for a while: its browser keeps no copy.
        var noStore = KioskViewing.IsVisitor(kioskContext)
            || (kioskContext is { IsKiosk: true } && !KioskCacheRules.AllowsKioskCache(kioskContext, wallId));
        var document = store.Find(wallId, sha) ?? await RebuildAsync(wallId, sha, shareToken, boulderId, ct);
        if (document is { HasScanMesh: true } && !await SeesScanImageryAsync(wallId, shareToken, ct))
        {
            return null;
        }

        return document is null ? null : new ServedView3DDocument(document, noStore);
    }

    /// <summary>
    /// Whether the caller may see the wall's scan imagery (<see cref="ScanViewAccess"/>) in the 3D view; never a share
    /// link, and never a kiosk tablet: the tablet keeps its wall's 3D on the device, and the scan mesh is not to be
    /// kept there. A wall's kiosk opt-in covers the photo viewer's scan view, which loads only what is looked at.
    /// </summary>
    private async Task<bool> SeesScanImageryAsync(Guid wallId, string? shareToken, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(shareToken) || kioskContext is { IsKiosk: true })
        {
            return false;
        }

        Guid? userId;
        try
        {
            userId = (await currentUserService.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            // Nobody signed in: only a kiosk tablet with nobody picked can still be allowed.
            userId = null;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await ScanViewAccess.AllowsAsync(db, wallId, userId, kioskContext, kioskKeys, ct);
    }

    private async Task<AssetAccess> AccessAsync(Guid wallId, string? shareToken, CancellationToken ct)
    {
        if (kioskContext is not null)
        {
            await kioskContext.InitializeAsync();
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return await AssetAccessGate.DecideAsync(db, wallId, shareToken, currentUserService, kioskContext, kioskKeys, ct);
    }

    private async Task<StoredView3DDocument?> RebuildAsync(Guid wallId, string sha, string? shareToken, Guid? boulderId, CancellationToken ct)
    {
        if (!store.TryBeginRebuild(wallId, timeProvider.GetUtcNow()))
        {
            return null;
        }

        Wall3DViewResult result;
        try
        {
            result = await views.BuildAsync(wallId, boulderId, shareToken, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            store.EndRebuild(wallId);
        }

        if (result is not { Status: Wall3DViewStatus.Ok, View: { } view })
        {
            return null;
        }

        var published = store.Publish(view);
        if (published.Sha != sha)
        {
            logger.LogInformation("View3d document {Sha} of wall {WallId} is not the current one; answered 404", sha, wallId);
            return null;
        }

        return store.Find(wallId, sha);
    }
}
