// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the sweep of the training folder removes, and what it leaves.</summary>
public sealed class TrainingFileSweepTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task OldFilesNoProjectNames_AreRemoved_ProjectFilesAndNewOnesStay()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var project = (await s.Projects().GetAsync(id))!.Project;
        var orphan = await s.Store.Files.SaveAsync([1, 2, 3], ".jpg", CancellationToken.None);
        var fresh = await s.Store.Files.SaveAsync([4, 5, 6], ".upload", CancellationToken.None);
        foreach (var name in new[] { project.ImageFile, project.PreviewFile, orphan })
        {
            File.SetLastWriteTimeUtc(s.Store.Files.ResolvePhysicalPath(name)!, DateTime.UtcNow.AddDays(-3));
        }

        var removed = await new TrainingFileSweep(h.RootContextFactory, s.Store).SweepAsync(CancellationToken.None);

        Assert.Equal(1, removed);
        var left = s.Store.Files.ListFiles().Select(f => f.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { project.ImageFile, project.PreviewFile, fresh }, left);
    }
}
