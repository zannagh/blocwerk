// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.ScanImport.Viewer;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A demo copy and a scan view import of its source serialise on the source's wall row (PostgreSQL, READ COMMITTED): the
/// import decides a scan file is no longer named and deletes it, which must not happen while a copy that has read the
/// source's file rows has not yet committed its own. Each side waits while the other holds the row.
/// </summary>
[Trait("Db", "Postgres")]
public class PostgresDemoSourceLockTests
{
    private static readonly byte[] Photo = [1, 2, 3];

    [PostgresFact]
    public async Task ASecondDemoCreate_WaitsForTheSourceWall_ThenIsRefused()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await DemoSourceScenario.SeedAsync(h);

        // The first copy draws the source's day shift, a write to its row that would wait on its own; the second one only
        // reads, under the lock, that the wall has its demo.
        await DemoSourceScenario.CopyAsync(h);

        await PostgresWallLockAssert.WaitsForTheWallAsync(
            h, h.WallId, () => Assert.ThrowsAsync<UserFacingException>(() => DemoSourceScenario.CopyAsync(h)));
    }

    [PostgresFact]
    public async Task ADemoRefresh_WaitsForTheSourceWall()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await DemoSourceScenario.SeedAsync(h);
        var made = await DemoSourceScenario.CopyAsync(h);

        await PostgresWallLockAssert.WaitsForTheWallAsync(h, h.WallId, () => DemoSourceScenario.RefreshAsync(h, made.WallId));
    }

    [PostgresFact]
    public async Task AScanViewPackageImport_WaitsForItsWall()
    {
        using var s = await ScanViewTransferTests.AppliedAsync(PostgresTestDatabase.Create());
        var package = await ScanViewTransferTests.ExportAsync(s);
        await ScanViewTransferTests.ForgetScanViewAsync(s);
        var service = await ScanViewTransferTests.ServiceAsync(s);

        await PostgresWallLockAssert.WaitsForTheWallAsync(
            s.Harness,
            s.WallId,
            async () => Assert.True((await service.ImportAsync(new MemoryStream(package), dryRun: false, default)).Applied));
    }

    [PostgresFact]
    public async Task AScanViewerImport_WaitsForItsWall()
    {
        using var s = await ScanViewerScenario.CreateAsync(PostgresTestDatabase.Create());
        await s.StageAsync(Photo);
        var folder = new ViewerFolderBuilder(Photo).Write(s.Folder);

        await PostgresWallLockAssert.WaitsForTheWallAsync(s.Harness, s.WallId, () => s.ImportAsync(folder));
    }
}
