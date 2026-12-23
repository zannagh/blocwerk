// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.Scan.Processing;
using Blocwerk.Web.Components.Shared.ModelCheck;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>What the page that checks a scan's 3D model does with a decision, and what it says when somebody was faster.</summary>
public sealed class WallModelCheckPageTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 2)]
    public async Task LooksRight_WaitsForEveryAnswer_ThenConfirmsWithThePiecesKept(bool keep, int segments)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);

        await page.PressAsync("Looks right");
        Assert.Contains("Choose one of the two.", await page.TextAsync());
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);

        await page.AnswerAsync(1, keep);
        await page.PressAsync("+");
        await page.PressAsync("Looks right");

        Assert.Equal(($"/walls/{s.WallId}", true), page.WentTo);
        Assert.Equal((WallCaptureStatus.Imported, 31), ((await s.Scan.CaptureAsync()).Status, (await s.WallAsync()).Angle));
        await using var db = h.CreateContext();
        Assert.Equal(segments, await db.WallSegments.CountAsync(x => x.WallId == s.WallId));
    }

    [Fact]
    public async Task Dropping_AsksFirst()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);

        await page.PressAsync("Drop this model");
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await page.PressAsync("Cancel");
        Assert.False(await page.HasAsync("Drop it"));
        await page.PressAsync("Drop this model");
        await page.PressAsync("Drop it");

        Assert.Equal(($"/walls/{s.WallId}", true), page.WentTo);
        Assert.Equal(WallScanProcessService.DiscardedReason, (await s.Scan.CaptureAsync()).Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewModelMeanwhile_IsShown_WithoutTheOldAnswers_AndStillWaits(bool confirm)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);
        await page.AnswerAsync(1, keep: true);
        await DropAsync(s);
        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, None);

        await DecideAsync(page, confirm);

        Assert.Null(page.WentTo);
        Assert.Contains(ModelCheckWords.NewModel, await page.TextAsync());
        Assert.Equal((0, false), (await page.AnsweredAsync(), await page.HasAsync("Drop it")));
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);

        // The page is about the new one now: the next decision counts.
        await page.AnswerAsync(1, keep: false);
        await page.PressAsync("Looks right");
        Assert.NotNull(page.WentTo);
    }

    [Theory]
    [InlineData("confirmed", ScanModelCheckState.Confirmed)]
    [InlineData("dropped", ScanModelCheckState.Dropped)]
    [InlineData("processing", ScanModelCheckState.Processing)]
    [InlineData("other model", ScanModelCheckState.WallHasOther)]
    public async Task WhoeverIsSecond_ReadsWhatIsKnown(string meanwhile, ScanModelCheckState state)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);
        await page.AnswerAsync(1, keep: true);
        await HappenAsync(h, s, meanwhile);

        await page.PressAsync("Looks right");

        Assert.Null(page.WentTo);
        Assert.Contains(ModelCheckWords.Sentence(state)!, await page.TextAsync());
        Assert.Equal((false, state == ScanModelCheckState.WallHasOther), (await page.HasAsync("Looks right"), await page.HasAsync("Drop this model")));
    }

    [Fact]
    public async Task AnOpenUpdate_StopsIt_ButKeepsTheAnswers()
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);
        await page.AnswerAsync(1, keep: true);
        await HappenAsync(h, s, "open update");

        await page.PressAsync("Looks right");

        var text = await page.TextAsync();
        Assert.Contains("Another update of this wall is open. Finish or discard it first. Open the update", text);
        Assert.Equal((1, true), (await page.AnsweredAsync(), await page.HasAsync("Looks right")));
    }

    [Theory]
    [InlineData("member", ModelCheckWords.AdminsOnly)]
    [InlineData("installation admin", WallScanProcessService.ConfirmNeedsWallAdmin)]
    public async Task RightsLostMeanwhile_CloseThePage(string who, string words)
    {
        using var h = new WallTestHarness();
        using var s = await ProposedAsync(h);
        await using var page = await ModelCheckPage.OpenAsync(s);
        await page.AnswerAsync(1, keep: true);
        await ScanConfirmRightsTests.BecomeAsync(h, s.WallId, who);

        await page.PressAsync("Looks right");

        Assert.Equal($"Check the 3D model {words}", (await page.TextAsync())[^(words.Length + 19)..]);
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await using var closed = await ModelCheckPage.OpenAsync(s);
        Assert.DoesNotContain((await s.WallAsync()).Name, await closed.TextAsync());
    }

    private static async Task DecideAsync(ModelCheckPage page, bool confirm)
    {
        if (confirm)
        {
            await page.PressAsync("Looks right");
            return;
        }

        await page.PressAsync("Drop this model");
        await page.PressAsync("Drop it");
    }

    private static async Task HappenAsync(WallTestHarness h, FirstScanScenario s, string what)
    {
        if (what == "confirmed")
        {
            await s.ConfirmAsync();
            return;
        }

        if (what == "dropped")
        {
            await DropAsync(s);
            return;
        }

        await using var db = h.CreateContext();
        switch (what)
        {
            case "processing":
                (await db.WallCaptures.SingleAsync(c => c.Id == s.Scan.ScanId)).Status = WallCaptureStatus.Processing;
                break;
            case "other model":
                db.WallGeometryModels.Add(new WallGeometryModel { WallId = s.WallId, Json = "{}", Source = "test", IsActive = true });
                break;
            default:
                db.WallUpdateSessions.Add(new WallUpdateSession { WallId = s.WallId, StagedGeneration = 1, CreatedByUserId = h.Owner.Id, Status = WallUpdateSessionStatus.Open });
                break;
        }

        await db.SaveChangesAsync();
    }

    private static Task DropAsync(FirstScanScenario s) => s.Scan.Service.DiscardProposalAsync(s.WallId, s.Scan.ScanId, null, None);

    private static async Task<FirstScanScenario> ProposedAsync(WallTestHarness h)
    {
        var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        return s;
    }
}
