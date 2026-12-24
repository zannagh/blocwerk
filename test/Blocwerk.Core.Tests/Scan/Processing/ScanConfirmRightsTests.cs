// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Who may confirm or drop the 3D model a scan made: the wall's own admins. An administrator of the installation may see and process the scan, and is told.</summary>
public sealed class ScanConfirmRightsTests
{
    [Theory]
    [InlineData("owner")]
    [InlineData("admin")]
    [InlineData("gym admin")]
    public async Task AnAdminOfTheWall_Confirms(string who)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await BecomeAsync(h, s.WallId, who);

        Assert.Null((await s.Scan.Service.GetProposalAsync(s.WallId, s.Scan.ScanId, CancellationToken.None)).ConfirmBlocked);
        var outcome = await s.ConfirmAsync();

        Assert.Equal((WallCaptureStatus.Imported, 30), (outcome.Status, (await s.WallAsync()).Angle));
    }

    [Fact]
    public async Task AnAdministratorOfTheInstallation_IsToldWhoHasToConfirm_AndNothingChanges()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        var angle = (await s.WallAsync()).Angle;
        await BecomeAsync(h, s.WallId, "installation admin");

        Assert.Equal(WallScanProcessService.ConfirmNeedsWallAdmin, (await s.Scan.Service.GetProposalAsync(s.WallId, s.Scan.ScanId, CancellationToken.None)).ConfirmBlocked);
        Assert.Equal(WallScanProcessService.ConfirmNeedsWallAdmin, (await s.Scan.Service.GetInfoAsync(s.WallId, s.Scan.ScanId, CancellationToken.None)).ConfirmBlocked);
        var refused = await Assert.ThrowsAsync<ScanUploadException>(s.ConfirmAsync);

        Assert.Equal((ScanUploadException.Forbidden, WallScanProcessService.ConfirmNeedsWallAdmin), (refused.StatusCode, refused.Message));
        Assert.Equal((WallCaptureStatus.ModelProposed, angle), ((await s.Scan.CaptureAsync()).Status, (await s.WallAsync()).Angle));
        await using var db = h.CreateContext();
        Assert.False(await db.WallGeometryModels.IgnoreQueryFilters().AnyAsync(m => m.WallId == s.WallId && m.IsActive));
        Assert.False(await db.WallSegments.AnyAsync(x => x.WallId == s.WallId));
    }

    [Theory]
    [InlineData("member")]
    [InlineData("outsider")]
    public async Task AnyoneElse_IsRefused(string who)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await BecomeAsync(h, s.WallId, who);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(s.ConfirmAsync);

        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("admin")]
    [InlineData("gym admin")]
    public async Task AnAdminOfTheWall_Drops(string who)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await BecomeAsync(h, s.WallId, who);

        await DropAsync(s);

        Assert.Equal((WallCaptureStatus.ProcessingFailed, 0), ((await s.Scan.CaptureAsync()).Status, await ModelsAsync(h, s.WallId)));
    }

    [Fact]
    public async Task AnAdministratorOfTheInstallation_MayNotDropItEither_AndIsToldWhy()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await BecomeAsync(h, s.WallId, "installation admin");

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => DropAsync(s));

        Assert.Equal((ScanUploadException.Forbidden, WallScanProcessService.ConfirmNeedsWallAdmin), (refused.StatusCode, refused.Message));
        Assert.Equal((WallCaptureStatus.ModelProposed, 1), ((await s.Scan.CaptureAsync()).Status, await ModelsAsync(h, s.WallId)));
    }

    [Theory]
    [InlineData("moderator")]
    [InlineData("member")]
    [InlineData("outsider")]
    public async Task AnyoneElse_MayNotDropIt(string who)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        await BecomeAsync(h, s.WallId, who);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => DropAsync(s));

        Assert.Equal((WallCaptureStatus.ModelProposed, 1), ((await s.Scan.CaptureAsync()).Status, await ModelsAsync(h, s.WallId)));
    }

    [Fact]
    public async Task AnAdministratorOfTheInstallation_StillProcessesUploadsAndRetriesAWallsFirstScan()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await BecomeAsync(h, s.WallId, "installation admin");

        await s.ProposeAsync();
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        var admin = h.ActingUser;
        h.ActingUser = h.Owner;
        await s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        h.ActingUser = admin;
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);

        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
    }

    [Fact]
    public async Task OnAWallWithAModel_TheirResultIsKept_AndAnAdminOfTheWallBringsItIn()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        Assert.Null((await s.Service.GetInfoAsync(s.Wall.WallId, s.ScanId, CancellationToken.None)).ConfirmBlocked);
        await BecomeAsync(h, s.Wall.WallId, "installation admin");

        // Said before the scan computer has worked for nothing.
        Assert.Equal(ScanResultImporter.ImportNeedsWallAdmin, (await s.Service.GetInfoAsync(s.Wall.WallId, s.ScanId, CancellationToken.None)).ConfirmBlocked);
        await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, CancellationToken.None);
        var folder = Directory.CreateTempSubdirectory("scan-rights-");
        try
        {
            var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync())).Write(Path.Combine(folder.FullName, "result.zip"));
            await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(zip), CancellationToken.None);
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        var failed = await s.CaptureAsync();
        Assert.Equal(
            (WallCaptureStatus.ProcessingFailed, $"Processing failed: {ScanResultImporter.ImportNeedsWallAdmin}{ScanResultImporter.KeptHint}"),
            (failed.Status, failed.Stage));

        await BecomeAsync(h, s.Wall.WallId, "owner");
        await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, CancellationToken.None);
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
    }

    private static Task DropAsync(FirstScanScenario s) =>
        s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);

    private static async Task<int> ModelsAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.IgnoreQueryFilters().CountAsync(m => m.WallId == wallId);
    }

    /// <summary>Acts as somebody with that part from here on.</summary>
    internal static async Task BecomeAsync(WallTestHarness h, Guid wallId, string who)
    {
        if (who == "owner")
        {
            h.ActingUser = h.Owner;
            return;
        }

        await using var db = h.CreateContext();
        var user = new User
        {
            Identifier = who, DisplayName = who, TermsAcceptedAt = DateTimeOffset.UtcNow, Role = who == "installation admin" ? IdentityRole.Admin : IdentityRole.User,
        };
        db.Users.Add(user);
        if (who is "admin" or "moderator" or "member")
        {
            db.WallMembers.Add(new WallMember { WallId = wallId, UserId = user.Id, Role = who switch { "admin" => WallRole.Admin, "moderator" => WallRole.Moderator, _ => WallRole.Member } });
        }
        else if (who == "gym admin")
        {
            var gym = new Gym { Name = "Gym", Address = "Street 1", OwnerId = h.Owner.Id };
            db.Gyms.Add(gym);
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = user.Id, Role = GymRole.Admin });
            (await db.Walls.IgnoreQueryFilters().FirstAsync(w => w.Id == wallId)).GymId = gym.Id;
        }

        await db.SaveChangesAsync();
        h.ActingUser = user;
    }
}
