// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Tests.HoldColors;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>What the app hears of a suggested direction: always apart from a set one, and never beside it.</summary>
public sealed class ProposedPullAnswersTests
{
    private static readonly ShapePoint Down = new() { Dx = 0, Dy = 0.05 };

    [Fact]
    public async Task StoredHolds_CarryTheSuggestion_UntilSomebodySetsADirection()
    {
        using var h = new WallTestHarness();
        var ids = (await h.SeedWallAsync(holdCount: 3)).Select(x => x.Id).ToList();
        await using (var db = h.CreateContext())
        {
            var holds = await db.Holds.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
            Assert.True(holds[ids[0]].ProposePull(Down, 4));

            // As a linked hold gets its direction: written past the rule that ends a suggestion.
            Assert.True(holds[ids[1]].ProposePull(Down, 4));
            (holds[ids[1]].PullDx, holds[ids[1]].PullDy) = (0.02, 0);
            await db.SaveChangesAsync();
        }

        await using var read = h.CreateContext();
        var document = (await HoldsDocumentBuilder.BuildAsync(read, h.WallId, default, suggestions: true))!.Holds.ToDictionary(x => x.Id);
        Assert.Equal((null, new ProposedPull(0, 0.05, 4)), (document[ids[0]].Pull, document[ids[0]].ProposedPull));
        Assert.Equal((new DocumentPoint(0.02, 0), null), (document[ids[1]].Pull, document[ids[1]].ProposedPull));
        Assert.DoesNotContain("proposedPull", JsonSerializer.Serialize(document[ids[2]], DataDocumentSchema.Options));

        var stored = await read.Holds.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        Assert.Equal(new ProposedPull(0, 0.05, 4), DevicePanelHold.From(stored[ids[0]]).ProposedPull);
        Assert.DoesNotContain("proposedPull", JsonSerializer.Serialize(DevicePanelHold.From(stored[ids[1]]), JsonSerializerOptions.Web));
    }

    [Fact]
    public void SendingNoPull_LeavesTheSuggestion_AndAClearedPullDoesNotBringItBack()
    {
        var hold = new Hold();
        Assert.True(hold.ProposePull(Down, 4));

        hold.SetPull(null);
        Assert.NotNull(hold.GetProposedPull());

        hold.SetPull(Down);
        hold.SetPull(null);
        Assert.Null(hold.GetProposedPull());
    }

    [Fact]
    public void AWatchedSearch_CountsTheDirections_AndSendsThem()
    {
        var wall = Guid.NewGuid();
        var previews = new RecognitionPreviews();
        using var run = previews.Begin(wall);
        run.Detected(
            [new Abstractions.DetectedHold(0.3, 0.3, 0.05, null, 0.9, 0.1, 0.08), new Abstractions.DetectedHold(0.6, 0.6, 0.05, null, 0.9, 0.1, 0.08)],
            HoldColorTestPhoto.BuildJpeg((0.5, 0.5, 0.05, HoldColorTestPhoto.Red)));
        run.Directing(2);
        run.Directed([(1, Down, 7)]);

        var answer = Assert.IsType<OkObjectResult>(DeviceRecognitionPreview.Answer(previews, wall, null, 0, editor: true));
        var seen = Assert.IsType<DeviceRecognitionPreview>(answer.Value);
        Assert.Equal(("Directing", 2, 1), (seen.Stage, seen.DirectionCount, seen.DirectedCount));
        Assert.Equal([null, new ProposedPull(0, 0.05, 7)], seen.Holds.Select(x => x.ProposedPull));
    }
}
