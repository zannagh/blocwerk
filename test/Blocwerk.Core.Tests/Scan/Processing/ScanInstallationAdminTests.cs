// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>An administrator of the installation who is no member of the wall may start it again, so that has to find the wall.</summary>
public sealed class ScanInstallationAdminTests
{
    [Fact]
    public async Task StartingAgain_IsOfferedAndEmptiesTheWall()
    {
        using var h = new WallTestHarness();
        using var s = await ScanStartAgainTests.AppliedAsync(h);
        await BecomeInstallationAdminAsync(h);

        var offer = await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None);
        Assert.Equal(s.Scan.ScanId, offer?.ScanId);
        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        Assert.Equal((0, 17), ((await s.WallAsync()).CurrentGeneration, (await s.WallAsync()).Angle));
    }

    private static async Task BecomeInstallationAdminAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var admin = new User { Identifier = "installation-admin", DisplayName = "Admin", Role = IdentityRole.Admin, TermsAcceptedAt = DateTimeOffset.UtcNow };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        h.ActingUser = admin;
    }
}
