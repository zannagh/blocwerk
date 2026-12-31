// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A recognition scope sends work to the queue. Paths that had none on a wall without the switch must still have none: they
/// open one only for a wall with it.
/// </summary>
public class OwnRunnersOnlyScopeTests
{
    [Fact]
    public async Task OnlyAWallWithTheSwitch_IsPutInTheQueuesScope()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        using (OwnRunnersOnlyScope.Open(h.DbContextFactory, h.WallId))
        {
            Assert.Null(RecognitionWallScope.Current);
        }

        await OwnOnlySwitch.SetAsync(h, h.WallId);

        using (OwnRunnersOnlyScope.Open(h.DbContextFactory, h.WallId))
        {
            Assert.Equal(h.WallId, RecognitionWallScope.Current);
        }
    }

    [Theory]
    [InlineData("Services/HoldFootprintService.cs")]
    [InlineData("Services/HoldOutlineUpgradeService.Apply.cs")]
    [InlineData("Services/HoldOutlineUpgradeService.cs")]
    [InlineData("Services/HoldProposalService.cs")]
    [InlineData("Services/HoldTexturePlacementService.Edited.cs")]
    [InlineData("Services/HoldTexturePlacementService.Outliers.cs")]
    [InlineData("Services/HoldTexturePlacementService.SurfaceJob.cs")]
    [InlineData("Services/HoldTexturePlacementService.cs")]
    [InlineData("Services/WallBigUpdateService.Moves.cs")]
    [InlineData("Services/WallBigUpdateService.Promote.cs")]
    public void APathThatHadNoScope_AsksFirst(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "Blocwerk.Core", "Blocwerk.Core.csproj")))
        {
            root = root.Parent;
        }

        var source = File.ReadAllText(Path.Combine(root!.FullName, "src", "Blocwerk.Core", file));

        Assert.Contains("OwnRunnersOnlyScope.Open(", source, StringComparison.Ordinal);
    }
}
