// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Web.Components.Pages.Administration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The limit for everybody's photos together: it stops new photos, not the work on those there are.</summary>
public sealed class TrainingTotalTests : IDisposable
{
    private const long Gb = 1024L * 1024 * 1024;
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task AFullTotal_RefusesEverybodysNewPhotos_ButLetsThePhotosThereBeSent()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        s.Settings.Training.TotalQuotaBytes = (await s.Projects().UsageAsync()).Bytes;
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Stranger.Id, true);

        foreach (var user in new[] { s.Stranger, s.Trainer })
        {
            s.ActAs(user);
            var refused = await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
            Assert.Equal(TrainingQuota.TotalFull, refused.Message);
            await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().EnsureCanUploadAsync(0));
        }

        Assert.Equal(2, s.StoredFiles());
        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));

        Assert.True(await s.Bundles().WithdrawAsync(id));
        await s.Projects().EnsureCanUploadAsync(0);
    }

    /// <summary>Not full yet, but this photo is larger than what is left.</summary>
    [Fact]
    public async Task APhotoLargerThanWhatIsLeft_IsRefused_AndLeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.TotalQuotaBytes = 1000;

        await s.Projects().EnsureCanUploadAsync(1000);
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().EnsureCanUploadAsync(1001));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));

        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task AWallsPhotos_CountToo_ButTyingAnUploadToItsPanelStoresNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        var upload = await s.Projects().CreateAsync(DrawnPhoto.Jpeg(11));
        s.Settings.Training.TotalQuotaBytes = (await s.Projects().UsageAsync()).Bytes;

        var result = await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation);

        Assert.Empty(result.Made);
        Assert.Equal([upload], result.AlreadyThere);
        var refusal = Assert.Single(result.Refused);
        Assert.Equal((s.RightPanel, TrainingQuota.TotalFull), (refusal.PanelId, refusal.Message));
        Assert.Equal(2, s.StoredFiles());
    }

    [Fact]
    public async Task OnlyAnAdministrator_ReadsTheTotal()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var mine = (await s.Projects().UsageAsync()).Bytes;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().TotalAsync());

        s.ActAs(s.Admin);
        Assert.Equal(new TrainingTotal(1, mine, 20 * Gb, GuestMaxBytes: 5 * Gb), await s.Access().TotalAsync());
    }

    [Theory]
    [InlineData(0, 0, false, false)]
    [InlineData(900, 0, false, false)]
    [InlineData(7, 10, false, false)]
    [InlineData(8, 10, true, false)]
    [InlineData(10, 10, true, true)]
    [InlineData(11, 10, true, true)]
    public void TheTotal_IsMarkedFrom80Percent(long gb, long max, bool marked, bool full)
    {
        var total = new TrainingTotal(3, gb * Gb, max * Gb);

        Assert.Equal((marked, full), (total.NearlyFull, total.Full));
    }

    [Theory]
    [InlineData(null, 20 * Gb)]
    [InlineData("", 20 * Gb)]
    [InlineData("0", 0)]
    [InlineData(" 5368709120 ", 5 * Gb)]
    public void TheSetting_IsANumberOfBytes_AndTwentyGigabytesWhenEmpty(string? value, long bytes) =>
        Assert.Equal(bytes, Configured(value).Training.TotalQuotaBytes);

    /// <summary>Never "no limit" without a word. The last one is what Helm makes of a large number without quotes.</summary>
    [Theory]
    [InlineData("5GB")]
    [InlineData("-1")]
    [InlineData("5.368.709.120")]
    [InlineData("99999999999999999999")]
    [InlineData("5.36870912e+09")]
    public void ASettingThatIsNoNumber_StopsTheStart_AndSaysWhatToWrite(string value)
    {
        var stopped = Assert.Throws<InvalidOperationException>(() => Configured(value));

        Assert.Contains($"TRAINING__TOTALQUOTABYTES: '{value}'", stopped.Message);
        Assert.Contains("0 for no limit", stopped.Message);
    }

    [Fact]
    public void TheAdministratorsLine_SaysHowFullItIs()
    {
        Assert.Contains("No total limit", WallTrainingUsersPanel.TotalText(new(310, 5 * Gb, 0)));
        Assert.Equal("12.4 of 20 GB used, 310 photos", WallTrainingUsersPanel.TotalText(new(310, 13_314_398_618, 20 * Gb)));
        Assert.Equal("5 of 10 GB used, 1 photo", WallTrainingUsersPanel.TotalText(new(1, 5 * Gb, 10 * Gb)));
        Assert.Contains("Nearly full", WallTrainingUsersPanel.TotalText(new(310, 8 * Gb, 10 * Gb)));
        Assert.Contains("Full: no new photos", WallTrainingUsersPanel.TotalText(new(310, 10 * Gb, 10 * Gb)));
    }

    private static BlocwerkSettings Configured(string? value) => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:Training:TotalQuotaBytes"] = value })
        .Build());
}
