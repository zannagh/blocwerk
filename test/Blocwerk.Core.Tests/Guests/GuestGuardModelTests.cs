// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// The guard knows every table's way to a wall: each entity type either leads to one through the model or is listed as
/// having none, and a save it cannot place is refused.
/// </summary>
public sealed class GuestGuardModelTests
{
    [Fact]
    public void EveryEntityType_LeadsToAWall_OrIsListedAsHavingNone()
    {
        using var h = new WallTestHarness();
        using var db = h.CreateContext();
        var types = db.Model.GetEntityTypes().ToList();

        var unplaced = types.Where(t => !WallReferences.Leads(t) && !WallLessEntities.Types.Contains(t.ClrType))
            .Select(t => t.ClrType.Name).Order(StringComparer.Ordinal).ToList();
        var both = types.Where(t => WallReferences.Leads(t) && WallLessEntities.Types.Contains(t.ClrType))
            .Select(t => t.ClrType.Name).ToList();
        var gone = WallLessEntities.Types.Where(c => types.All(t => t.ClrType != c)).Select(c => c.Name).ToList();

        Assert.True(unplaced.Count == 0, "Tie these to a wall in the model, or list them in WallLessEntities: " + string.Join(", ", unplaced));
        Assert.Empty(both);
        Assert.Empty(gone);
    }

    [Fact]
    public async Task AGuestsSave_WhoseWallCannotBeTold_IsRefused()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        await using var db = h.CreateContext();
        db.CurrentUserId = s.Guest.Id;
        db.Attempts.Add(new Attempt { BoulderId = Guid.NewGuid(), UserId = s.Guest.Id, Type = AttemptType.Send });

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => db.SaveChangesAsync());
    }
}
