// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests.HoldScans;

public sealed class HoldScanDeletionTests : IDisposable
{
    private readonly HoldScanTestBed bed = new();

    public void Dispose() => bed.Dispose();

    [Fact]
    public async Task TheOwnersDelete_LeavesTheIdsAlone_AndNoFile()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;

        Assert.True(await bed.Service().DeleteAsync(scan.Id));
        Assert.True(await bed.Service().DeleteAsync(scan.Id));

        var row = Assert.Single(await bed.RowsAsync());
        Assert.Equal((owner.Id, scan.Id, HoldScanStatus.Deleted), (row.UserId, row.Id, row.Status));
        Assert.Equal((string.Empty, string.Empty, 0L), (row.Name, row.Way, row.Bytes));
        Assert.Null(row.Folder);
        Assert.Null(row.Sha256);
        Assert.Null(row.ModelSha256);
        Assert.Null(row.CreatedAt);
        Assert.Null(row.CompletedAt);
        Assert.False(bed.HasFolder(scan.Folder!.Value));
    }

    [Fact]
    public async Task NobodyElse_ReachesAScan_NotEvenTheWallsOwnerOrAnAdministrator()
    {
        await bed.Harness.SeedWallAsync();
        var member = await bed.Harness.AddMemberAsync("climber@test", WallRole.Member);
        var scan = await bed.SeedAsync(member.Id);
        var admin = await bed.AddUserAsync("administrator");
        admin.Role = IdentityRole.Admin;

        foreach (var other in new[] { bed.Harness.Owner, admin })
        {
            bed.Harness.ActingUser = other;
            Assert.False(await bed.Service().DeleteAsync(scan.Id));
            Assert.False(await bed.Service().DeleteAsync(Guid.NewGuid()));
        }

        Assert.Equal(HoldScanStatus.Complete, Assert.Single(await bed.RowsAsync()).Status);
        Assert.True(bed.HasFolder(scan.Folder!.Value));
    }

    [Fact]
    public async Task AKiosk_AndAKeySession_AreRefused()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(Guid.NewGuid());
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => bed.Service(kiosk: kiosk).DeleteAsync(scan.Id));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => bed.Service(apiKey: key).DeleteAsync(scan.Id));

        Assert.Equal(HoldScanStatus.Complete, Assert.Single(await bed.RowsAsync()).Status);
        Assert.True(bed.HasFolder(scan.Folder!.Value));
    }
}
