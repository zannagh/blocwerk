// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A wall at generation 3 whose holds were carried from generation 2, for the device reads of an earlier generation
/// (<see cref="DeviceGenerationReadsController"/>).
/// </summary>
internal static class GenerationReadScenario
{
    public const int Current = 3;

    public static DeviceGenerationReadsController Controller(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.BoulderService, Panels(h))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };

    private static IWallPanelService Panels(WallTestHarness h) =>
        new WallPanelService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);

    /// <summary>Adds <paramref name="count"/> holds at <paramref name="generation"/> and returns their ids.</summary>
    public static async Task<List<Guid>> AddHoldsAsync(WallTestHarness h, int generation, int count)
    {
        await using var db = h.CreateContext();
        var holds = Enumerable.Range(0, count)
            .Select(i => new Hold { WallId = h.WallId, X = 0.1 * (i + 1), Y = 0.1 * (generation + 1), Radius = 0.02, Generation = generation })
            .ToList();
        db.Holds.AddRange(holds);
        await db.SaveChangesAsync();
        return [.. holds.Select(x => x.Id)];
    }

    /// <summary>Records that each of <paramref name="older"/> (generation 2) became the hold of <paramref name="newer"/> at the same index.</summary>
    public static async Task LinkAsync(WallTestHarness h, IReadOnlyList<Guid> older, IReadOnlyList<Guid> newer)
    {
        await using var db = h.CreateContext();
        db.HoldGenerationLinks.AddRange(older.Select((id, i) => new HoldGenerationLink
        {
            WallId = h.WallId,
            OldHoldId = id,
            NewHoldId = newer[i],
            Kind = HoldGenerationLinkKind.Same,
            FromGeneration = Current - 1,
            ToGeneration = Current,
        }));
        await db.SaveChangesAsync();
    }

    /// <summary>Adds a published boulder on <paramref name="wallId"/> whose first hold is its start.</summary>
    public static async Task<Guid> AddBoulderAsync(WallTestHarness h, Guid wallId, IReadOnlyList<Guid> holdIds, bool archived = false)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = wallId, Name = "Carried", CreatedByUserId = h.Owner.Id, IsArchived = archived };
        db.Boulders.Add(boulder);
        db.BoulderHolds.AddRange(holdIds.Select((id, i) => new BoulderHold
        {
            BoulderId = boulder.Id,
            HoldId = id,
            Type = i == 0 ? HoldType.Start : HoldType.Normal,
            Usage = HoldUsage.HandAndFoot,
        }));
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    /// <summary>Makes somebody who is on no wall the caller.</summary>
    public static async Task ActAsOutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var outsider = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(outsider);
        await db.SaveChangesAsync();
        h.ActingUser = outsider;
    }
}
