// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.HoldScans;

public sealed class HoldScanSettingsTests
{
    private const long Gigabyte = 1024L * 1024 * 1024;

    [Fact]
    public void HoldScansAreOff_UnlessTheDeploymentTurnsThemOn()
    {
        var settings = From([]);

        Assert.False(settings.Enabled);
        Assert.Equal(
            (5 * Gigabyte, 50 * Gigabyte, 10 * Gigabyte),
            (settings.MaxBytesPerUser, settings.MaxTotalBytes, settings.MinFreeDiskBytes));
    }

    [Fact]
    public void TheRoomAndTheSwitch_AreTheDeploymentsSettings()
    {
        var settings = From(new()
        {
            ["Blocwerk:HoldScans:Enabled"] = "true",
            ["Blocwerk:HoldScans:MaxBytesPerUser"] = "100",
            ["Blocwerk:HoldScans:MaxTotalBytes"] = "200",
            ["Blocwerk:HoldScans:MinFreeDiskBytes"] = "300",
        });

        Assert.True(settings.Enabled);
        Assert.Equal((100L, 200L, 300L), (settings.MaxBytesPerUser, settings.MaxTotalBytes, settings.MinFreeDiskBytes));
    }

    private static HoldScanSettings From(Dictionary<string, string?> values) =>
        new BlocwerkSettings(new ConfigurationBuilder().AddInMemoryCollection(values).Build()).HoldScans;
}
