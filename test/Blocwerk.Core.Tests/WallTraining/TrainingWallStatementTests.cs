// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the owner agrees to, and the notice that comes before it.</summary>
public sealed class TrainingWallStatementTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    /// <summary>
    /// Changed the text? Raise <see cref="TrainingWallStatement.Version"/>, so that every owner is asked again, and put both here.
    /// </summary>
    [Fact]
    public void TheText_BelongsToItsVersion() =>
        Assert.Equal(
            (1, "dd30b74fb498ea605744131873c93c2f4780e138905643c8aa4ecfb5e194ae28"),
            (TrainingWallStatement.Version, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(TrainingWallStatement.Text)))));

    [Fact]
    public void TheText_SaysWhatStays()
    {
        foreach (var said in new[] { "not published", "administrator", "painted grey", "at once", "Backups", "copies downloaded before stay", "fingerprint", "keeps what it learned" })
        {
            Assert.Contains(said, TrainingWallStatement.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnUnreadNotice_ShowsTheSwitch_ButSwitchesNothingOnAndMakesNoPhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await ForgetNoticeAsync();

        Assert.Equal(new TrainingWallConsentState(false, null, false, true, 0), await s.Consents().GetAsync(h.WallId));
        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version));
        Assert.Equal(TrainingGate.NoticeUnreadMessage, refused.Message);

        await s.Access().ReadNoticeAsync(TrainingNotice.Version);
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        await ForgetNoticeAsync();

        // The notice changed since: no photo until it is read, and switching off still works.
        Assert.True((await s.Consents().GetAsync(h.WallId))!.On);
        Assert.Null(await s.WallPhotos().OfferAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation));
        await s.Consents().SwitchOffAsync(h.WallId);
        Assert.False((await s.Consents().GetAsync(h.WallId))!.On);
    }

    private async Task ForgetNoticeAsync()
    {
        await using var db = h.CreateContext();
        await db.TrainingNoticeReads.ExecuteDeleteAsync();
    }
}
