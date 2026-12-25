// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.VirtualHoldKit;

namespace Blocwerk.Core.Tests;

/// <summary><c>/api/v1/walls/{w}/border</c>, and the key posture of it and the virtual hold routes.</summary>
public sealed class BorderRouteTests
{
    private const string Triangle = """{"points":[{"dx":0,"dy":0},{"dx":1,"dy":0.1},{"dx":0.5,"dy":1}]}""";

    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    public async Task AnAdmin_SavesReadsAndRemovesTheBorder_OfThisWallOnly(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var other = await AddWallAsync(f.Harness);
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        var api = Border(f.Harness);
        var empty = Answer<DeviceBorderResponse>(await api.Get(f.Harness.WallId, default));
        Assert.Equal((f.PanelId, 0, true), (empty.PanelId, empty.Points.Count, empty.CanEdit));

        var saved = Answer<DeviceBorderResponse>(await api.Put(f.Harness.WallId, Body<DeviceBorderRequest>(Triangle), default));
        Assert.Equal([new DocumentPoint(0, 0), new DocumentPoint(1, 0.1), new DocumentPoint(0.5, 1)], saved.Points);
        Assert.Equal(saved.Points, Answer<DeviceBorderResponse>(await api.Get(f.Harness.WallId, default)).Points);
        Assert.Equal(3, await StoredAsync(f.Harness, f.Harness.WallId));
        Assert.Null(await StoredAsync(f.Harness, other));
        var batch = Assert.Single(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
        Assert.StartsWith($"{ApiWriteAudit.LabelPrefix}{DeviceWallBorderController.SaveAction} key:", batch.Label);

        var removed = Answer<DeviceBorderResponse>(await api.Put(f.Harness.WallId, Body<DeviceBorderRequest>("""{"points":[]}"""), default));
        Assert.Empty(removed.Points);
        Assert.Equal(0, await StoredAsync(f.Harness, f.Harness.WallId));
    }

    [Fact]
    public async Task AWallWithoutPanels_HasNoPanelId_AndTwoHundredPointsFit()
    {
        using var f = new PanelCropFixture();
        await f.Harness.SeedWallAsync(holdCount: 0);
        var points = Enumerable.Range(0, DeviceWallBorderController.MaxPoints).Select(i => $$"""{"dx":{{(i % 2 == 0 ? 0 : 1)}},"dy":0.5}""");

        var saved = Answer<DeviceBorderResponse>(await Border(f.Harness).Put(
            f.Harness.WallId, Body<DeviceBorderRequest>($$"""{"points":[{{string.Join(',', points)}}]}"""), default));

        Assert.Null(saved.PanelId);
        Assert.Equal(DeviceWallBorderController.MaxPoints, saved.Points.Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"points":null}""")]
    [InlineData("""{"points":[{"dx":0,"dy":0},{"dx":1,"dy":1}]}""")]
    [InlineData("""{"points":[{"dx":0,"dy":0},{"dx":1,"dy":1},null]}""")]
    [InlineData("""{"points":[{"dx":0,"dy":0},{"dx":1,"dy":1},{"dx":1.01,"dy":0}]}""")]
    [InlineData("""{"points":[{"dx":0,"dy":0},{"dx":1,"dy":1},{"dx":0,"dy":-0.01}]}""")]
    [InlineData("toomany")]
    [InlineData("nan")]
    public async Task PointsThatAreNoBorder_Are400(string json)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var body = json switch
        {
            "toomany" => new DeviceBorderRequest { Points = [.. Enumerable.Range(0, 201).Select(_ => new Entities.ShapePoint())] },
            "nan" => new DeviceBorderRequest { Points = [new() { Dx = double.NaN }, new(), new()] },
            _ => Body<DeviceBorderRequest>(json),
        };

        Refused(await Border(f.Harness).Put(f.Harness.WallId, body, default), 400, DeviceWallBorderController.PointsShape);

        Assert.Null(await StoredAsync(f.Harness, f.Harness.WallId));
        Assert.Empty(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
    }

    [Theory]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task WhoIsNoAdmin_ReadsIt_AndGets403OnSaving_WhateverTheBody(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);
        var api = Border(f.Harness);

        Assert.False(Answer<DeviceBorderResponse>(await api.Get(f.Harness.WallId, default)).CanEdit);
        Refused(await api.Put(f.Harness.WallId, Body<DeviceBorderRequest>(Triangle), default), 403, DeviceWallRefusal.AdminsOnly);
        Refused(await api.Put(f.Harness.WallId, Body<DeviceBorderRequest>("{}"), default), 403, DeviceWallRefusal.AdminsOnly);
        Assert.Null(await StoredAsync(f.Harness, f.Harness.WallId));
    }

    [Fact]
    public async Task ANonMember_AndAnUnknownWall_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        Assert.IsType<NotFoundResult>(await Border(f.Harness).Get(Guid.NewGuid(), default));
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);

        Assert.IsType<NotFoundResult>(await Border(f.Harness).Get(f.Harness.WallId, default));
        Assert.IsType<NotFoundResult>(await Border(f.Harness).Put(f.Harness.WallId, Body<DeviceBorderRequest>(Triangle), default));
    }

    [Theory]
    [InlineData("GET", "api/v1/walls/{wallId:guid}/border")]
    [InlineData("PUT", "api/v1/walls/{wallId:guid}/border")]
    [InlineData("POST", "api/v1/walls/{wallId:guid}/holds/{holdId:guid}/make-actual")]
    [InlineData("POST", "api/v1/walls/{wallId:guid}/holds/join-virtual")]
    public void APlainKey_DoesNotReachTheRoute(string method, string route)
    {
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e =>
            e.RoutePattern.RawText == route
            && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) == true));

        Assert.Equal(BlocwerkPolicies.DeviceApiKey, endpoint.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        Assert.NotNull(endpoint.Metadata.GetMetadata<DeviceKeyOnlyAttribute>());
    }

    private static async Task<int?> StoredAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(w => w.Id == wallId);
        return wall.BorderPoints?.Count;
    }
}
