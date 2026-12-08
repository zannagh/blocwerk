// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The limits around the scan file routes: refused keys per address stop before any key is looked up, and the file lists
/// of running scan jobs are bounded and dropped.
/// </summary>
public class RunnerScanLimitsTests
{
    [Fact]
    public void AnAddressThatSendsTooManyRefusedKeys_WaitsForTheWindow()
    {
        var now = DateTimeOffset.UtcNow;
        var keys = new RunnerRefusedKeys(() => now);
        for (var i = 0; i < RunnerRefusedKeys.MaxPerWindow; i++)
        {
            Assert.False(keys.Blocked("10.0.0.1"));
            keys.Record("10.0.0.1");
        }

        Assert.True(keys.Blocked("10.0.0.1"));
        Assert.False(keys.Blocked("10.0.0.2"));
        now += RunnerRefusedKeys.Window;
        Assert.False(keys.Blocked("10.0.0.1"));
    }

    [Fact]
    public async Task TheFileLists_AreBounded_AndDropped()
    {
        var tables = new ScanJobFileTables();
        var scans = Enumerable.Range(0, ScanJobFileTables.Capacity + 1).Select(_ => Guid.NewGuid()).ToList();
        var loads = 0;
        foreach (var scan in scans)
        {
            await tables.GetAsync(scan, () =>
            {
                loads++;
                return Task.FromResult<string?>("""{"files":[{"name":"video/seg0-000.mov","bytes":3,"sha256":"ab"}]}""");
            });
        }

        Assert.Equal(ScanJobFileTables.Capacity, tables.Count);
        await tables.GetAsync(scans[0], () =>
        {
            loads++;
            return Task.FromResult<string?>("""{"files":[]}""");
        });
        Assert.Equal(scans.Count + 1, loads);

        tables.Drop(scans[^1]);
        Assert.Equal(ScanJobFileTables.Capacity - 1, tables.Count);
    }
}
