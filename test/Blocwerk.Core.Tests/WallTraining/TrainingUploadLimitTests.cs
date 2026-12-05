// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>How uploads are kept from using up the server: one per user, a size cap, a few decoded at once.</summary>
public sealed class TrainingUploadLimitTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task OneUser_HasOneUploadAtATime()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        using var slow = new HeldStream(DrawnPhoto.Jpeg(1));
        var first = s.Projects().CreateAsync(slow);
        await slow.Reading.Task.WaitAsync(Patience);

        var second = await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
        Assert.Equal(TrainingUploadSlots.Busy, second.Message);

        slow.Release();
        await first.WaitAsync(Patience);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg(2));
        Assert.Equal(2, (await s.Projects().ListAsync()).Count);
    }

    [Fact]
    public async Task AnUploadOverTheLimit_IsRefused_AndLeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.MaxUploadBytes = 10_000;
        s.RenewSlots();

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));

        Assert.Contains("larger than", refused.Message);
        Assert.Equal(0, s.StoredFiles());
        Assert.Empty(await s.Projects().ListAsync());
    }

    [Fact]
    public async Task TheReceivedUpload_IsRemovedOnceStored()
    {
        using var s = await TrainingScenario.SeedAsync(h);

        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        Assert.DoesNotContain(s.Store.Files.ListFiles(), f => f.Name.EndsWith(".upload", StringComparison.Ordinal));
        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task AnotherUsersSlowHeic_DoesNotHoldUpAnUpload()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        var converter = new HeldConverter(DrawnPhoto.Jpeg(3), held: true);
        s.Converter = converter;

        s.ActAs(s.Trainer);
        var heic = s.Projects().CreateAsync(HeldConverter.Heic(1200, 900));
        await converter.Entered.Task.WaitAsync(Patience);

        s.ActAs(s.Admin);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg(4)).WaitAsync(Patience);

        s.ActAs(s.Trainer);
        converter.Release();
        await heic.WaitAsync(Patience);
    }

    [Fact]
    public async Task AConvertedHeic_IsNotTurnedTwice()
    {
        using var s = await TrainingScenario.SeedAsync(h);

        // The converter's pixels are upright already; its JPEG still says "turn a quarter".
        s.Converter = new HeldConverter(ExifJpeg.Build(DrawnPhoto.Jpeg(5, 1200, 900)));
        var id = await s.Projects().CreateAsync(HeldConverter.Heic(1200, 900));

        var project = (await s.Projects().GetAsync(id))!.Project;
        Assert.Equal((1200, 900), (project.ImageWidth, project.ImageHeight));
    }
}
