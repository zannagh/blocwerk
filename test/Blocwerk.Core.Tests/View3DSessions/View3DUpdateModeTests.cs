// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// Update mode in a 3D view session: the session the app opened for the admin running the update sees the view, as that
/// admin does on the web; a session opened for anyone else, and a plain visitor, see "being updated".
/// </summary>
public sealed class View3DUpdateModeTests
{
    [Theory]
    [InlineData(WallVisitScope.View3D, true, Wall3DViewStatus.Ok)]
    [InlineData(WallVisitScope.View3D, false, Wall3DViewStatus.UnderMaintenance)]
    [InlineData(WallVisitScope.Wall, true, Wall3DViewStatus.UnderMaintenance)]
    public async Task TheUpdatingAdminsSession_SeesTheView(WallVisitScope scope, bool openedForTheAdmin, Wall3DViewStatus expected)
    {
        using var harness = new WallTestHarness();
        await Wall3DViewAccessTests.SeedAsync(harness, withGeometry: true);
        var admin = Guid.NewGuid();
        Wall wall;
        await using (var db = harness.CreateContext())
        {
            wall = await db.Walls.SingleAsync(w => w.Id == harness.WallId);
            wall.UnderMaintenance = true;
            wall.MaintenanceByUserId = admin;
            await db.SaveChangesAsync();
        }

        VisitFixture.GoAnonymous(harness);
        var kiosk = VisitFixture.Visitor(harness.WallId);
        kiosk.VisitorScope.Returns(scope);
        kiosk.VisitorCreatorId.Returns(openedForTheAdmin ? admin : Guid.NewGuid());
        var walls = Substitute.For<IWallService>();
        walls.GetWallAsync(harness.WallId).Returns(wall);
        var service = new Wall3DViewService(
            walls,
            harness.CurrentUser,
            harness.DbContextFactory,
            Wall3DViewAccessTests.Captures(harness, kiosk),
            NullLogger<Wall3DViewService>.Instance,
            kioskContext: kiosk);

        Assert.Equal(expected, await service.StatusAsync(harness.WallId));
    }
}
