// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The demo wall itself and its settings: shape, angles, styles and hold types. Its photo comes with
/// its panels (<see cref="DemoWallContent"/>). A fresh row owned by the demo owner, marked as the demo and linked to its source, with a share token
/// for reading and no invite; a refresh sets the same settings again on the same row. Staging, look-over, maintenance
/// and kiosk state and the description stay behind.
/// </summary>
internal static class DemoWallShell
{
    /// <summary>The suffix of the demo's name.</summary>
    public const string NameSuffix = " · Demo";

    /// <summary>The new demo wall, unsaved.</summary>
    /// <param name="source">The wall copied from.</param>
    /// <param name="ownerId">The demo owner.</param>
    /// <param name="live">Whether it gets its share token at once; else it is read by nobody until it gets one.</param>
    /// <param name="lookOver">The app admin's choices.</param>
    /// <param name="gymSwitch">Whether the source wall's gym only uses its own runners.</param>
    /// <returns>The wall row.</returns>
    public static Wall Build(Wall source, Guid ownerId, bool live, DemoLookOver lookOver, bool gymSwitch = false)
    {
        var wall = new Wall { Name = string.Empty, OwnerId = ownerId, IsDemo = true, ShareToken = live ? WallTokens.Create() : null };
        Apply(source, wall, lookOver, gymSwitch);
        return wall;
    }

    /// <summary>
    /// Sets the demo's copied settings from <paramref name="source"/>, on a new demo or in place on a refresh; the demo's
    /// id, owner and share token stay as they are.
    /// </summary>
    /// <param name="source">The wall copied from.</param>
    /// <param name="wall">The demo wall.</param>
    /// <param name="lookOver">The app admin's choices: the wall's name.</param>
    /// <param name="gymSwitch">Whether the source wall's gym only uses its own runners; a demo is in no gym.</param>
    public static void Apply(Wall source, Wall wall, DemoLookOver lookOver, bool gymSwitch = false)
    {
        wall.Name = Clip(lookOver.Name(DemoLookOverKind.WallName, source.Name), 256 - NameSuffix.Length) + NameSuffix;
        wall.DemoSourceWallId = source.Id;
        wall.OnlyOwnRunners = source.OnlyOwnRunners || gymSwitch;
        (wall.Photo, wall.PhotoContentType) = (null, null);
        wall.Angle = source.Angle;
        wall.BorderPoints = source.BorderPoints?.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy }).ToList();
        wall.CurrentGeneration = source.CurrentGeneration;
        wall.LinksFinalizedGeneration = source.LinksFinalizedGeneration;
        wall.LinkedHoldWinnerCol = source.LinkedHoldWinnerCol;
        wall.LinkedHoldWinnerRow = source.LinkedHoldWinnerRow;
        wall.LinkedHoldSyncVersion = source.LinkedHoldSyncVersion;
        wall.GlyphsEnabled = source.GlyphsEnabled;
        wall.AllowInBetweenGrades = source.AllowInBetweenGrades;
        wall.MarkerSizeMm = source.MarkerSizeMm;
        wall.VolumesHaveFlatSides = source.VolumesHaveFlatSides;
    }

    /// <summary>Adds the source wall's segments, styles and hold types to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="sourceId">The wall copied from.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="lookOver">The app admin's choices: renamed segments, styles and hold types.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes once the rows are added.</returns>
    public static async Task AddSettingsAsync(
        BlocwerkDbContext db, Guid sourceId, Guid demoId, DemoLookOver lookOver, CancellationToken ct)
    {
        foreach (var s in await db.WallSegments.AsNoTracking().Where(s => s.WallId == sourceId).ToListAsync(ct))
        {
            db.WallSegments.Add(new WallSegment
            {
                WallId = demoId,
                Name = lookOver.Name(DemoLookOverKind.SegmentName, s.Name),
                Angle = s.Angle,
                Yaw = s.Yaw,
                Kind = s.Kind,
                Points = [.. s.Points.Select(p => new ShapePoint { Dx = p.Dx, Dy = p.Dy })],
                SortOrder = s.SortOrder,
                MarkerSegmentIndex = s.MarkerSegmentIndex,
                MeasuredAngle = s.MeasuredAngle,
                MeasuredYaw = s.MeasuredYaw,
            });
        }

        foreach (var s in await db.WallStyles.AsNoTracking().Where(s => s.WallId == sourceId).ToListAsync(ct))
        {
            db.WallStyles.Add(new WallStyle { WallId = demoId, Flag = s.Flag, Name = lookOver.Name(DemoLookOverKind.StyleName, s.Name), IsHidden = s.IsHidden });
        }

        foreach (var t in await db.WallHoldTypes.AsNoTracking().Where(t => t.WallId == sourceId).ToListAsync(ct))
        {
            db.WallHoldTypes.Add(new WallHoldType { WallId = demoId, Flag = t.Flag, Name = lookOver.Name(DemoLookOverKind.HoldTypeName, t.Name), IsHidden = t.IsHidden });
        }
    }

    private static string Clip(string name, int max) => name.Length <= max ? name : name[..max];
}
