// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the photos are used for is read before the first use, and again when the text changed.</summary>
public sealed class TrainingNoticeTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task NothingIsUploaded_BeforeTheNoticeIsRead_AndItIsAskedOnce()
    {
        using var s = await TrainingScenario.SeedAsync(h, noticeRead: false);

        Assert.Equal(new TrainingEntry(true, false, NoticeUnread: true), await s.Access().MineAsync());
        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));
        Assert.Equal(TrainingGate.NoticeUnreadMessage, refused.Message);
        Assert.Equal(0, s.StoredFiles());

        await s.Access().ReadNoticeAsync(TrainingNotice.Version);
        var first = await ReadAsync(s.Trainer);
        await s.Access().ReadNoticeAsync(TrainingNotice.Version);

        Assert.Equal(new TrainingEntry(true, false), await s.Access().MineAsync());
        Assert.NotEqual(Guid.Empty, await s.Projects().CreateAsync(DrawnPhoto.Jpeg()));
        Assert.Equal(TrainingNotice.Version, first.TextVersion);
        Assert.Equal(first.ReadAt, (await ReadAsync(s.Trainer)).ReadAt);
    }

    [Fact]
    public async Task AChangedText_StopsNewWork_UntilItIsRead_ButNotTakingAPhotoBack()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);
        await using (var db = h.CreateContext())
        {
            await db.TrainingNoticeReads.ExecuteUpdateAsync(x => x.SetProperty(n => n.TextVersion, TrainingNotice.Version - 1));
        }

        Assert.True((await s.Access().MineAsync()).NoticeUnread);
        Assert.False((await s.Drafts().GetAsync(id))!.Editable);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Bundles().ConfirmAsync(id, stamp));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().RenameAsync(id, "x"));
        await Assert.ThrowsAsync<TrainingRefusedException>(() => s.Access().ReadNoticeAsync(TrainingNotice.Version - 1));

        await s.Access().ReadNoticeAsync(TrainingNotice.Version);
        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, stamp));

        await using (var db = h.CreateContext())
        {
            await db.TrainingNoticeReads.ExecuteDeleteAsync();
        }

        Assert.True(await s.Bundles().WithdrawAsync(id));
        Assert.True(await s.Projects().DeleteAsync(id));
    }

    [Fact]
    public async Task OnlyWhoMayUseIt_ReadsTheNotice()
    {
        using var s = await TrainingScenario.SeedAsync(h, noticeRead: false);
        s.ActAs(s.Stranger);

        Assert.Equal(default, await s.Access().MineAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Access().ReadNoticeAsync(TrainingNotice.Version));

        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingNoticeReads.ToListAsync());
    }

    [Fact]
    public async Task OpenToEverybody_LetsAnAccountInThatNobodySwitchedOn_AfterTheNotice()
    {
        using var s = await TrainingScenario.SeedAsync(h, noticeRead: false);
        s.ActAs(s.Stranger);
        s.Settings.Training.OpenToEverybody = true;

        Assert.Equal(new TrainingEntry(true, false, NoticeUnread: true), await s.Access().MineAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg()));
        await s.Access().ReadNoticeAsync(TrainingNotice.Version);
        var id = await s.ReadyAsync();
        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));

        s.Settings.Training.OpenToEverybody = false;
        Assert.Equal(new TrainingEntry(false, true), await s.Access().MineAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(2)));
    }

    [Fact]
    public async Task OpenToEverybody_LetsNoTabletOrVisitorIn()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.Settings.Training.OpenToEverybody = true;

        foreach (var gate in new[] { s.Gate(TrainingScenario.Kiosk(h.WallId)), s.Gate(TrainingScenario.Visitor(h.WallId)), s.Gate(apiKey: TrainingScenario.ApiKey()) })
        {
            Assert.False((await s.Access(gate).MineAsync()).Visible);
            Assert.NotNull(await Record.ExceptionAsync(() => s.Access(gate).ReadNoticeAsync(TrainingNotice.Version)));
            Assert.NotNull(await Record.ExceptionAsync(() => s.Projects(gate).CreateAsync(DrawnPhoto.Jpeg())));
        }

        Assert.Equal(0, s.StoredFiles());
    }

    /// <summary>Changed the text? Raise <see cref="TrainingNotice.Version"/>, so that everybody reads the new one, and put both here.</summary>
    [Fact]
    public void TheText_BelongsToItsVersion()
    {
        var text = string.Join('\n', TrainingNotice.Sections.SelectMany(s => new[] { s.Heading, s.Text }).Prepend(TrainingNotice.Title));

        Assert.Equal((1, "242fd2d06c14c0be450c783e0051f8a96c95854f471fe662568bedb7ba5963f3"), (TrainingNotice.Version, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))));
    }

    [Fact]
    public void TheNotice_SaysWhatPeopleHaveToKnow()
    {
        var text = string.Join(' ', TrainingNotice.Sections.Select(s => s.Text));

        foreach (var said in new[] { "train the hold detector", "not published", "administrators", "painted grey", "withdraw", "Backups", "fingerprint", "keeps what it learned" })
        {
            Assert.Contains(said, text, StringComparison.Ordinal);
        }
    }

    private async Task<TrainingNoticeRead> ReadAsync(User user)
    {
        await using var db = h.CreateContext();
        return await db.TrainingNoticeReads.AsNoTracking().SingleAsync(n => n.UserId == user.Id);
    }
}
