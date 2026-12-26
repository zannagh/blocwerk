// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>Keeps guest entry available even when nobody has followed a direct wall link since startup.</summary>
public sealed class GuestWalls(
    PublicOnlyDbContextFactory reads, PublicWallSet walls, RootDbContextFactory root,
    BlocwerkSettings settings, ILogger<GuestWalls> logger, TimeSpan? interval = null) : BackgroundService
{
    private volatile bool demoReady;
    private volatile bool gymsListed;
    private bool failing;

    /// <summary>Gets a value indicating whether to offer guest browsing, without a query on the sign-in path.</summary>
    public bool Available => !reads.Closed && (HasWalls || HasGyms);

    /// <summary>Gets a value indicating whether there is a public wall or the demo to show.</summary>
    public bool HasWalls => walls.HasListedWalls || demoReady;

    /// <summary>Gets a value indicating whether there is a gym a visitor may see, as of the last check.</summary>
    public bool HasGyms => gymsListed;

    /// <summary>Gets a value indicating whether the public pages are switched on.</summary>
    public bool Enabled => !reads.Closed;

    /// <summary>Recheck the demo before publishing its share link. Only availability is cached.</summary>
    public async Task<(PublicWallListItem Wall, string Token)?> DemoAsync(CancellationToken ct)
    {
        if (!Enabled || settings.DemoWallId is not { } id)
        {
            return null;
        }

        await using var db = root.CreateDbContext();
        var demo = await Demo(db, id)
            .Select(w => new { w.Name, w.ShareToken })
            .SingleOrDefaultAsync(ct);

        // An empty token is no token; it is not compared in SQL.
        if (demo is null || string.IsNullOrEmpty(demo.ShareToken))
        {
            return null;
        }

        var covers = await CoverPhotoShas.ReadAsync(db, Demo(db, id), [id], ct);
        return (new PublicWallListItem(id, demo.Name, covers.GetValueOrDefault(id)), demo.ShareToken);
    }

    // The app and the website publish the same demo. Never expose a real wall's token through a mistaken setting.
    internal static IQueryable<Wall> Demo(BlocwerkDbContext db, Guid id) =>
        db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == id && w.IsDemo && w.ShareToken != null && !w.Members.Any());

    internal async Task RefreshAsync(CancellationToken ct)
    {
        if (Enabled)
        {
            await walls.RefreshAsync(reads);

            // Before the demo, so that a demo check that fails does not hide the gyms.
            await using (var db = reads.CreateDbContext())
            {
                gymsListed = await db.Gyms.AnyAsync(gym => !gym.IsHidden, ct);
            }

            demoReady = await DemoAsync(ct) is not null;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (Enabled && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RefreshAsync(stoppingToken);
                if (failing)
                {
                    failing = false;
                    logger.LogInformation("The guest demo check works again");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Whatever fails here must never escape and stop the host. Log once per change of state, not every pass.
                demoReady = false;
                if (!failing)
                {
                    failing = true;
                    logger.LogWarning(ex, "Could not check the guest demo");
                }
            }

            await Task.Delay(interval ?? PublicWallSet.DefaultRefresh, stoppingToken);
        }
    }
}
