// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// <c>PUT …/projects/{id}/holds/{holdId}/right</c>: the app says a hold is right, or takes that back. That only a linked
/// device key reaches it is held by <see cref="DeviceApiRoutePostureTests"/>.
/// </summary>
public sealed class MeWallTrainingRightTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task Right_ChecksTheHold_AndAnswersWhatIsLeft_AndTakingItBackPutsItOnTheListAgain()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        var (first, second) = (draft.Unchecked[0], draft.Unchecked[1]);

        var right = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, first, draft.Stamp, true));

        Assert.Equal([second], right.Unchecked);
        var after = await DraftAsync(s, id);
        Assert.Equal((right.Stamp, first), (after.Stamp, Assert.Single(after.Holds, x => x.SaidRight).Id));
        Assert.Equal([second], after.Unchecked);

        var back = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, first, right.Stamp, false));

        Assert.Equal([first, second], back.Unchecked);
        Assert.DoesNotContain((await DraftAsync(s, id)).Holds, x => x.SaidRight);
    }

    [Fact]
    public async Task WhatTheDraftSaysAlready_IsAnsweredWithoutASave()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        var hold = draft.Unchecked[0];

        // Nobody said it: taking it back must not uncheck a hold that counts for another reason, such as an edit.
        var edited = draft.Holds.Single(x => x.Id == hold) with { X = 0.45 };
        var saved = Answer<DeviceTrainingSaved>(await Controller(s).SaveDraft(id, new(draft.Stamp, [], [edited], []), default));
        var nothing = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, hold, saved.Stamp, false));

        Assert.Equal(saved.Stamp, nothing.Stamp);
        Assert.DoesNotContain(hold, nothing.Unchecked!);

        var other = draft.Unchecked[1];
        var said = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, other, saved.Stamp, true));
        var again = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, other, said.Stamp, true));

        Assert.Equal(said.Stamp, again.Stamp);
        Assert.Empty(again.Unchecked!);
    }

    [Fact]
    public async Task OnAnOldStamp_ItIs409_AndNothingIsWritten()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        var (first, second) = (draft.Unchecked[0], draft.Unchecked[1]);
        var said = Answer<DeviceTrainingRightSaved>(await SayAsync(s, id, first, draft.Stamp, true));

        // Another hold, and the same press once more after its answer was lost.
        foreach (var hold in new[] { second, first })
        {
            var stale = Assert.IsType<ConflictObjectResult>(await SayAsync(s, id, hold, draft.Stamp, true));
            Assert.Equal(MeWallTrainingLabelsController.Stale, Assert.IsType<ApiErrorResponse>(stale.Value).Message);
        }

        var after = await DraftAsync(s, id);
        Assert.Equal(said.Stamp, after.Stamp);
        Assert.Equal([second], after.Unchecked);
    }

    /// <summary>Two phones on one photo: both read the draft at the same stamp, and one writes first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoAtTheSameMoment_OneIsSaved_AndTheOtherIs409(bool sameHold)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        var (first, second) = (draft.Unchecked[0], draft.Unchecked[1]);
        IActionResult? other = null;
        var between = new BeforeDraftUpdate(async () => other = await SayAsync(s, id, first, draft.Stamp, true));
        var late = new TrainingDraftService(
            new InterceptedFactory(h.DbContextFactory.ConnectionString, between), s.Gate(), Substitute.For<ITrainingDetectionQueue>());

        var refused = await Controller(s, late).SayRight(id, sameHold ? first : second, new DeviceTrainingRight(draft.Stamp, true), default);

        Assert.True(between.Ran);
        var saved = Answer<DeviceTrainingRightSaved>(other!);
        var stale = Assert.IsType<ConflictObjectResult>(refused);
        Assert.Equal(MeWallTrainingLabelsController.Stale, Assert.IsType<ApiErrorResponse>(stale.Value).Message);
        var after = await DraftAsync(s, id);
        Assert.Equal((draft.Stamp + 1, saved.Stamp), (after.Stamp, after.Stamp));
        Assert.Equal(first, Assert.Single(after.Holds, x => x.SaidRight).Id);
        Assert.Equal([second], after.Unchecked);
    }

    [Fact]
    public async Task SomebodyElsesPhoto_AndAPhotoAlreadySent_Are404()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var draft = await DraftAsync(s, id);
        var hold = draft.Holds[0].Id;

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        Assert.IsType<NotFoundResult>(await SayAsync(s, id, hold, draft.Stamp, true));

        s.ActAs(s.Trainer);
        Assert.Equal(draft.Stamp, await s.StampAsync(id));
        await s.Bundles().ConfirmAsync(id, draft.Stamp);
        Assert.IsType<NotFoundResult>(await SayAsync(s, id, hold, await s.StampAsync(id), true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASwitchedOffPerson_Is403_AlsoForWhatTheDraftSaysAlready(bool right)
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);

        var off = Assert.IsType<ObjectResult>(await SayAsync(s, id, draft.Unchecked[0], draft.Stamp, right));

        Assert.Equal(StatusCodes.Status403Forbidden, off.StatusCode);
        Assert.Equal(TrainingGate.NotEnabledMessage, Assert.IsType<ApiErrorResponse>(off.Value).Message);
        Assert.Equal(draft.Stamp, await s.StampAsync(id));
    }

    [Fact]
    public async Task WithTheNoticeUnread_ItIs403()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);
        await using (var db = h.CreateContext())
        {
            await db.TrainingNoticeReads.Where(n => n.UserId == s.Trainer.Id).ExecuteDeleteAsync();
        }

        var unread = Assert.IsType<ObjectResult>(await SayAsync(s, id, draft.Unchecked[0], draft.Stamp, true));

        Assert.Equal(StatusCodes.Status403Forbidden, unread.StatusCode);
        Assert.Equal(TrainingGate.NoticeUnreadMessage, Assert.IsType<ApiErrorResponse>(unread.Value).Message);
    }

    [Fact]
    public async Task AHoldThatIsGone_AndABodyWithoutBothFields_Are400()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = await DraftAsync(s, id);

        Assert.IsType<BadRequestObjectResult>(await SayAsync(s, id, Guid.NewGuid(), draft.Stamp, true));
        Assert.IsType<BadRequestObjectResult>(await SayAsync(s, id, Guid.NewGuid(), draft.Stamp, false));
        Assert.IsType<BadRequestObjectResult>(await SayAsync(s, id, draft.Unchecked[0], null, true));
        Assert.IsType<BadRequestObjectResult>(await SayAsync(s, id, draft.Unchecked[0], draft.Stamp, null));
        Assert.Equal(draft.Stamp, await s.StampAsync(id));
    }

    private static Task<IActionResult> SayAsync(TrainingScenario s, Guid id, Guid hold, int? stamp, bool? right) =>
        Controller(s).SayRight(id, hold, new DeviceTrainingRight(stamp, right), default);

    private static async Task<DeviceTrainingDraft> DraftAsync(TrainingScenario s, Guid id) =>
        Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default));

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static MeWallTrainingLabelsController Controller(TrainingScenario s, ITrainingDraftService? drafts = null) =>
        new(drafts ?? s.Drafts(), s.Bundles(), NullLogger<MeWallTrainingLabelsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
