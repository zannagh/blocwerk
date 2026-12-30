// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// <c>…/projects/{id}/draft</c>, <c>/areas</c>, <c>/detect-again</c>, <c>/confirm-check</c> and <c>/confirm</c>: labelling a
/// training photo from the app through the web's draft and bundle services.
/// </summary>
public sealed class MeWallTrainingLabelsControllerTests
{
    [Fact]
    public async Task TheDraft_OpensWithTheDetectedHolds_AndASaveMovesTheStamp()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();

        var draft = Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default));
        Assert.True(draft.Editable);
        Assert.Equal("Done", draft.Detection);
        Assert.Equal(2, draft.Holds.Count);
        Assert.All(draft.Holds, hold => Assert.True(hold.Detected));

        var moved = draft.Holds[0] with { X = 0.35, Color = "red" };
        var added = new DeviceTrainingHold(Guid.NewGuid(), 0.8, 0.8, 0.03, null, "blue", HoldCategory.Foot, null, null, false, null);
        var saved = Answer<DeviceTrainingSaved>(await Controller(s).SaveDraft(
            id, new(draft.Stamp, [added], [moved], [draft.Holds[1].Id]), default));
        Assert.NotEqual(draft.Stamp, saved.Stamp);

        var after = Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default));
        Assert.Equal([moved.Id, added.Id], after.Holds.Select(x => x.Id));
        Assert.Equal(("red", 0.35), (after.Holds[0].Color, after.Holds[0].X));
        Assert.True(after.Holds[0].Detected);
        Assert.Equal(HoldCategory.Foot, after.Holds[1].Category);
    }

    [Fact]
    public void AChangedHold_KeepsWhatTheAppDoesNotCarry()
    {
        var stored = new TrainingHold
        {
            Id = Guid.NewGuid(),
            X = 0.5,
            Y = 0.5,
            Radius = 0.02,
            Shape = [new ShapePoint { Dx = 0.01, Dy = 0 }, new ShapePoint { Dx = 0, Dy = 0.01 }, new ShapePoint { Dx = -0.01, Dy = 0 }],
            ShapeControls = [new ShapePoint { Dx = 0.01, Dy = 0.01 }],
            Holes = [[new ShapePoint { Dx = 0, Dy = 0 }]],
            StackedOnId = Guid.NewGuid(),
        };
        var same = DeviceTrainingHold.From(stored) with { Color = "green" };

        var kept = same.ToHold(Guid.NewGuid(), stored);
        Assert.NotNull(kept.ShapeControlPoints);
        Assert.NotNull(kept.ShapeHoles);
        Assert.Equal(stored.StackedOnId, kept.StackedOnHoldId);
        Assert.Equal("green", kept.Color);

        var reshaped = (same with { Shape = [new ShapePoint { Dx = 0.02, Dy = 0 }, new ShapePoint { Dx = 0, Dy = 0.02 }, new ShapePoint { Dx = -0.02, Dy = 0 }] })
            .ToHold(Guid.NewGuid(), stored);
        Assert.Null(reshaped.ShapeControlPoints);
        Assert.NotNull(reshaped.ShapeHoles);
    }

    [Theory]
    [InlineData("category")]
    [InlineData("material")]
    [InlineData("colour")]
    [InlineData("grip")]
    public async Task AHoldTheLabelsCannotHold_Is400(string label)
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default));
        var hold = draft.Holds[0];

        var bad = label switch
        {
            "category" => hold with { Category = (HoldCategory)99 },
            "material" => hold with { Material = (HoldMaterial)99 },
            "colour" => hold with { Color = new string('r', TrainingDraftEdit.MaxColorLength + 1) },
            _ => hold with { HandType = (HoldHandType)99 },
        };

        Assert.IsType<BadRequestObjectResult>(await Controller(s).SaveDraft(id, new(draft.Stamp, [], [bad], []), default));
        Assert.Equal(draft.Stamp, await s.StampAsync(id));
    }

    [Fact]
    public async Task AnAddReusingAnId_Is400()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var draft = Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default));
        var hold = draft.Holds[0];

        var reused = Assert.IsType<BadRequestObjectResult>(await Controller(s).SaveDraft(id, new(draft.Stamp, [hold with { X = 0.9 }], [], []), default));
        Assert.Equal(MeWallTrainingLabelsController.AddedIdTaken, Assert.IsType<ApiErrorResponse>(reused.Value).Message);
        Assert.Equal(draft.Stamp, await s.StampAsync(id));
    }

    [Fact]
    public async Task ASaveOnAnOldStamp_Is409_AndNothingChanges()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var stamp = await s.StampAsync(id);
        Answer<DeviceTrainingSaved>(await Controller(s).SaveAreas(id, new(stamp, [], true), default));

        var stale = Assert.IsType<ConflictObjectResult>(await Controller(s).SaveDraft(id, new(stamp, [], [], []), default));
        Assert.Equal(MeWallTrainingLabelsController.Stale, Assert.IsType<ApiErrorResponse>(stale.Value).Message);
        Assert.IsType<BadRequestObjectResult>(await Controller(s).SaveDraft(id, new(null, [], [], []), default));
    }

    [Fact]
    public async Task TheAreas_AreStoredWithTheirKindAndReason()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var area = new DeviceTrainingArea(Guid.NewGuid(), TrainingAreaKind.Ignore, TrainingIgnoreReason.Person, TrainingArea.Box(0.1, 0.1, 0.2, 0.3), false);

        Answer<DeviceTrainingSaved>(await Controller(s).SaveAreas(id, new(await s.StampAsync(id), [area], false), default));

        var stored = Assert.Single(Answer<DeviceTrainingDraft>(await Controller(s).Draft(id, default)).Areas);
        Assert.Equal((TrainingAreaKind.Ignore, TrainingIgnoreReason.Person, 4), (stored.Kind, stored.Reason, stored.Points.Count));
    }

    [Fact]
    public async Task Confirm_IsRefusedWithTheFirstBlock_ThenFreezesVersionOne()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var blocked = await s.DetectedAsync(seed: 1);

        var check = Answer<DeviceTrainingCheck>(await Controller(s).Check(blocked, null, default));
        Assert.False(check.CanConfirm);
        var refused = Assert.IsType<BadRequestObjectResult>(await Controller(s).Confirm(blocked, new(await s.StampAsync(blocked)), default));
        Assert.Equal(check.Blocks[0], Assert.IsType<ApiErrorResponse>(refused.Value).Message);

        var ready = await s.ReadyAsync(seed: 2);
        Assert.True(Answer<DeviceTrainingCheck>(await Controller(s).Check(ready, null, default)).CanConfirm);
        Assert.Equal(1, Answer<DeviceTrainingConfirmed>(await Controller(s).Confirm(ready, new(await s.StampAsync(ready)), default)).Version);
    }

    [Fact]
    public async Task AnotherUsersProject_Is404_AndASwitchedOffUser403OnASave()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        var stamp = await s.StampAsync(id);

        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);
        Assert.IsType<NotFoundResult>(await Controller(s).Draft(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).SaveDraft(id, new(stamp, [], [], []), default));
        Assert.IsType<NotFoundResult>(await Controller(s).Check(id, null, default));
        Assert.IsType<NotFoundResult>(await Controller(s).DetectAgain(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Confirm(id, new(stamp), default));

        await s.Access().SetEnabledAsync(s.Trainer.Id, false);
        s.ActAs(s.Trainer);
        var off = Assert.IsType<ObjectResult>(await Controller(s).SaveAreas(id, new(stamp, [], true), default));
        Assert.Equal(StatusCodes.Status403Forbidden, off.StatusCode);
    }

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static MeWallTrainingLabelsController Controller(TrainingScenario s) =>
        new(s.Drafts(), s.Bundles(), NullLogger<MeWallTrainingLabelsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
