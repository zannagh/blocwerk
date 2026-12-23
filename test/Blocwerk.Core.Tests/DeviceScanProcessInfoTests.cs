// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan;
using Blocwerk.Core.Tests.Scan.Processing;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/scans/{id}/process</c> for the companion app: the web's "Process this scan" panel through the
/// same service, for whoever the web shows it to (the wall's owner and admins, administrators of the installation); a
/// member without the role gets 403, anyone else and another wall 404.
/// </summary>
public sealed class DeviceScanProcessInfoTests
{
    [Fact]
    public async Task TheOwner_ReadsThePanel_AsTheWebShowsIt()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        var info = Info(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default));

        Assert.Contains(new ScanPanelPhoto(ScanPhotoPackage.Placed, 1, -2), info.Photos);
        Assert.Equal((scanId, true, false, (string?)null, (Guid?)null), (info.ScanId, info.HasActiveModel, info.OpenUpdate, info.Blocked, info.JobId));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(info, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(
            ["scanId", "photos", "hasActiveModel", "openUpdate", "blocked", "jobId", "runner", "confirmBlocked"],
            json.RootElement.EnumerateObject().Select(e => e.Name));
        Assert.Equal(["state", "reason", "message", "lastSeenAt"], json.RootElement.GetProperty("runner").EnumerateObject().Select(e => e.Name));
        Assert.Equal("None", json.RootElement.GetProperty("runner").GetProperty("state").GetString());
        Assert.Equal(["file", "col", "row"], json.RootElement.GetProperty("photos")[0].EnumerateObject().Select(e => e.Name));
    }

    [Fact]
    public async Task WhileTheScansOwnJobIsClaimed_TheRunnerNoticeIsNull_NotBusyWithAnotherJob()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.Service.StartAsync(h.WallId, scanId, null, default);
        var runner = new GpuRunner
        {
            Name = "own", OwnerUserId = h.Owner.Id, KeyHash = Guid.NewGuid().ToString("N"), KeyPrefix = "bwr_x",
            Capabilities = "splat,process-scan", LastSeenAt = p.Clock.GetUtcNow(),
        };
        await using (var db = h.CreateContext())
        {
            db.GpuRunners.Add(runner);
            db.GpuRunnerWalls.Add(new GpuRunnerWall { RunnerId = runner.Id, WallId = h.WallId });
            await db.SaveChangesAsync();
        }

        Assert.Equal(ScanRunnerState.Online, Info(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default)).Runner!.State);
        Assert.NotNull(await p.Queue.TryClaimAsync(runner, null, default));

        var info = Info(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default));

        Assert.Null(info.Runner);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(info, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("runner").ValueKind);
    }

    [Fact]
    public async Task AWallAdmin_AndASiteAdminWhoIsNoMember_ReadIt_AndAWallWithoutAModelIsNotBlockedWithCreateOn()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h, uploads: new Blocwerk.Core.Capture.Scan.ScanUploadOptions { CreateEnabled = true });
        var scanId = await p.ReceivePhotoScanAsync(withModel: false);

        h.ActingUser = await h.AddMemberAsync("admin@test", WallRole.Admin);
        Assert.Null(Info(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default)).Blocked);
        h.ActingUser = await OutsiderAsync(h, IdentityRole.Admin);
        Assert.False(Info(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default)).HasActiveModel);
    }

    [Fact]
    public async Task AModeratorOrGuest_Gets403_AnOutsiderOrAnotherWall404_AnUnknownScan404()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        Refused(await Controller(p).GetScanProcess(h.WallId, Guid.NewGuid(), p.Service, default), 404);
        Assert.IsType<NotFoundResult>(await Controller(p).GetScanProcess(Guid.NewGuid(), scanId, p.Service, default));
        h.ActingUser = await h.AddMemberAsync("moderator@test", WallRole.Moderator);
        Refused(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default), 403);
        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        Refused(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default), 403);
        h.ActingUser = await OutsiderAsync(h, IdentityRole.User);
        Assert.IsType<NotFoundResult>(await Controller(p).GetScanProcess(h.WallId, scanId, p.Service, default));
    }

    [Fact]
    public async Task ARealScanAddressedThroughAnotherWallTheCallerAdministers_Is404()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        var other = await OtherWallAdminAsync(h);

        h.ActingUser = other.Admin;

        Refused(await Controller(p).GetScanProcess(other.WallId, scanId, p.Service, default), 404);
    }

    private static ScanProcessInfo Info(IActionResult result) =>
        Assert.IsType<ScanProcessInfo>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        Assert.IsType<ApiErrorResponse>(refused.Value);
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h, IdentityRole role)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = $"outsider-{role}@test", DisplayName = "Outsider", Role = role };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<(User Admin, Guid WallId)> OtherWallAdminAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var admin = new User { Identifier = "other-admin@test", DisplayName = "Other admin" };
        db.Users.Add(admin);
        var wall = new Wall { Name = "Other Wall", OwnerId = admin.Id, Photo = [1, 2, 3], PhotoContentType = "image/jpeg" };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = admin.Id, Role = WallRole.Admin });
        await db.SaveChangesAsync();
        return (admin, wall.Id);
    }

    private static DeviceWallAdminController Controller(ScanProcessScenario p) =>
        new(p.Harness.DbContextFactory, p.Harness.CurrentUser, p.Scans.Modes, p.Scans.Service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
