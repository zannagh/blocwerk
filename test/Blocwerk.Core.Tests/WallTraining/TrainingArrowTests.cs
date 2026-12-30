// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.PanelCrop;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Export;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A label's pull direction and squeeze axis: kept through every step, and never a word on the outline.</summary>
public sealed class TrainingArrowTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task APhotoMadeFromAWall_BringsTheArrows_AndTheyCheckNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.05, IsAutoDetected = true, Confidence = 0.9 };
        hold.SetPull(Arrow(0.02, 0.03));
        hold.SetSqueeze(Arrow(0.04, 0));
        var made = await s.MadeAsync(hold);
        await s.DetectAsync(made, new DetectedHold(0.3, 0.4, 0.05, null, 0.9));

        var bundled = Assert.Single((await s.DocumentAsync(made)).Holds);

        Assert.Equal(1, Length(bundled.Pull!), 3);
        Assert.Equal(new double[] { 1, 0 }, bundled.Squeeze!);
        Assert.False(bundled.Checked);
        Assert.Equal([BundleOrigins.FromWall], bundled.Actions);
    }

    [Fact]
    public async Task ASuggestedDirection_IsNoTrainingLabel()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.05, IsAutoDetected = true, Confidence = 0.9 };
        Assert.True(hold.ProposePull(Arrow(0.02, 0.03), 20));
        var made = await s.MadeAsync(hold);
        await s.DetectAsync(made, new DetectedHold(0.3, 0.4, 0.05, null, 0.9));

        Assert.Null(Assert.Single((await s.DocumentAsync(made)).Holds).Pull);
    }

    [Fact]
    public async Task AWallsPhotoMadeAfterACrop_HasTheArrowAsItPointedBefore()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var hold = new Hold { X = 0.4, Y = 0.4, Radius = 0.03, PullDx = 0.05, PullDy = 0.05 };
        await s.SeedPanelsAsync(hold);
        double[] before;
        await using (var db = h.CreateContext())
        {
            using var photo = SkiaSharp.SKBitmap.Decode((await db.WallPanels.SingleAsync(p => p.Id == s.LeftPanel)).Photo);
            before = new BundleGeometry(photo.Width, photo.Height).Direction(Arrow(0.05, 0.05))!;
        }

        var crop = new PanelCropService(h.DbContextFactory, h.CurrentUser, NullLogger<PanelCropService>.Instance);

        // Another shape, and still large enough for a training photo.
        await crop.CropAsync(h.WallId, s.LeftPanel, new PanelCropRect(0.1, 0, 0.7, 1), confirmRemovals: true);
        await s.Consents().SwitchOnAsync(h.WallId, TrainingWallStatement.Version);
        Assert.Empty((await s.WallPhotos().MakeAsync(h.WallId, TrainingScenario.Generation)).Refused);
        Guid made;
        await using (var db = h.CreateContext())
        {
            made = await db.TrainingProjects.Where(p => p.SourcePanelId == s.LeftPanel).Select(p => p.Id).SingleAsync();
        }

        var after = Assert.Single((await s.DocumentAsync(made)).Holds).Pull!;

        Assert.Equal(before[0], after[0], 0.02);
        Assert.Equal(before[1], after[1], 0.02);
    }

    [Fact]
    public async Task DrawingAnArrow_IsSaved_AndLeavesWhatWasChecked()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.DetectedAsync();
        await s.Drafts().SaveAreasAsync(id, await s.StampAsync(id), [], wholeImageChecked: true);
        var before = (await s.Drafts().GetAsync(id))!;
        var hold = TrainingHoldMapper.ToHold(before.Labels.Holds[0], id);
        hold.SetPull(Arrow(0, 0.05));

        await s.Drafts().SaveAsync(id, before.Stamp, new TrainingDraftChanges([], [hold], []));

        var after = (await s.Drafts().GetAsync(id))!.Labels;
        Assert.Equal((0d, 0.05), (after.Holds[0].Pull!.Dx, after.Holds[0].Pull!.Dy));
        Assert.True(after.WholeImageChecked);

        // Drawn and cleared again before the next save: the hold is sent, and nothing about it changed.
        await s.Drafts().SaveAsync(id, await s.StampAsync(id), new TrainingDraftChanges([], [hold], []));
        Assert.True((await s.Drafts().GetAsync(id))!.Labels.WholeImageChecked);

        hold.Color = "red";
        await s.Drafts().SaveAsync(id, await s.StampAsync(id), new TrainingDraftChanges([], [hold], []));
        Assert.False((await s.Drafts().GetAsync(id))!.Labels.WholeImageChecked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void AnArrow_VouchesForNoHold_AlsoNotForOneFromAWall(bool? vouched)
    {
        var label = new TrainingHold { Id = Guid.NewGuid(), X = 0.3, Y = 0.3, Radius = 0.03, Confidence = 0.9, Vouched = vouched, FromWall = vouched is null ? null : true };
        var hold = TrainingHoldMapper.ToHold(label, Guid.NewGuid());
        hold.SetPull(Arrow(0, 0.05));

        var after = TrainingHoldMapper.ToLabel(hold, label);

        Assert.NotNull(after.Pull);
        Assert.Equal((label.Vouched, label.FromWall), (after.Vouched, after.FromWall));
        var (proposal, draft) = (new TrainingLabels { Holds = [label] }, new TrainingLabels { Holds = [after] });
        Assert.Equal([label.Id], TrainingUnchecked.Of(draft, proposal, 100, 100));
    }

    [Fact]
    public void AnArrow_IsADirectionInPixels_OnAPhotoThatIsNotSquare()
    {
        var geometry = new BundleGeometry(2000, 1000);

        Assert.Equal(new double[] { 0.8944, 0.4472 }, geometry.Direction(Arrow(0.01, 0.01))!);
        Assert.Equal(new double[] { -1, 0 }, geometry.Direction(Arrow(-0.3, 0))!);
        Assert.Null(geometry.Direction(null));
        Assert.Null(geometry.Direction(Arrow(0, 0)));
    }

    [Fact]
    public void ABundleFromBefore_StillReads_AndOneWithoutArrowsLooksTheSame()
    {
        const string before = """
            {"format":"blocwerk-training/1","image":{"width":100,"height":50,"sha256":"x","similarityHash":"0","mirrorSimilarityHash":"0","sharpness":1,"peoplePainted":0},
             "holds":[{"id":"00000000-0000-0000-0000-000000000001","box":[1,1,2,2],"outline":[[1,1],[3,1],[3,3]],"outlineSource":"Manual","category":"Hand",
             "origins":[],"actions":["added"],"checked":true,"checkedBy":"edited"}]}
            """;

        var hold = Assert.Single(JsonSerializer.Deserialize<BundleDocument>(before, BundleZip.Json)!.Holds);

        Assert.True(hold.Checked);
        Assert.Null(hold.Pull);
        var written = JsonSerializer.Serialize(hold, BundleZip.Json);
        Assert.DoesNotContain("pull", written, StringComparison.Ordinal);
        Assert.DoesNotContain("squeeze", written, StringComparison.Ordinal);
        var arrow = JsonSerializer.Deserialize<BundleHold>(JsonSerializer.Serialize(hold with { Pull = [0, 1] }, BundleZip.Json), BundleZip.Json)!;
        Assert.Equal(new double[] { 0, 1 }, arrow.Pull!);
    }

    [Fact]
    public void TheDownload_HasTheArrowsInCoco_AndCountsThem()
    {
        double[][] square = [[10, 10], [30, 10], [30, 30], [10, 30]];
        var frame = new ExportFrame(
            [], 100, 50, [new ExportLabel(ExportLabel.Hold, square, null) { Pull = [0, 1], Squeeze = [1, 0] }, new ExportLabel(ExportLabel.Hold, square, null)], 0, 0);
        var coco = new CocoWriter();
        coco.Add("images/train/a.jpg", frame);
        var report = new ExportReport(null, DateTimeOffset.UtcNow);
        report.Add(Guid.NewGuid(), "train", frame);

        using var json = JsonDocument.Parse(coco.Write());
        var annotations = json.RootElement.GetProperty("annotations");
        Assert.Equal("[0,1]", annotations[0].GetProperty("pull").GetRawText());
        Assert.Equal("[1,0]", annotations[0].GetProperty("squeeze").GetRawText());
        Assert.False(annotations[1].TryGetProperty("pull", out _));
        var counts = JsonSerializer.SerializeToElement(report.Finish(0), BundleZip.Json);
        Assert.Equal((1, 1), (counts.GetProperty("labelsWithPull").GetInt32(), counts.GetProperty("labelsWithSqueeze").GetInt32()));
    }

    /// <summary>Who agreed to the hold detector alone gave no photo for outlines or directions, and the download says so.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void TheFrame_TakesTheArrowsFromTheBundle_OnlyUnderTheStatementThatNamesThem(int? statement, bool allThree)
    {
        using var photo = new SkiaSharp.SKBitmap(100, 50);
        using var encoded = SkiaSharp.SKImage.FromBitmap(photo).Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 95);
        var label = new TrainingHold { Id = Guid.NewGuid(), X = 0.5, Y = 0.5, Radius = 0.05, Pull = Arrow(0, 0.1), Squeeze = Arrow(0.1, 0) };
        var draft = new TrainingLabels { Holds = [label], WholeImageChecked = true };
        var bundle = new BundleDocument
        {
            Image = new BundleImage(100, 50, "x", "0", "0", 100, 0),
            Rights = new BundleRights("OwnPhoto", null, null, null, statement, "s", null),
            Holds = BundleLabels.Build(draft, new TrainingLabels(), new BundleGeometry(100, 50)).Holds,
            WholeImageChecked = true,
        };

        var frame = ExportFramer.Frame(bundle, encoded.ToArray());

        var framed = Assert.Single(frame.Labels);
        Assert.Equal(allThree ? new double[] { 0, 1 } : null, framed.Pull);
        Assert.Equal(allThree ? new double[] { 1, 0 } : null, framed.Squeeze);
        Assert.Equal(allThree ? "holds,outlines,directions" : "holds", string.Join(',', frame.TrainFor));
        Assert.Equal((!allThree, allThree), (framed.IsBox, framed.Outline.Length > 4));
    }

    [Theory]
    [InlineData("", 0.1)] // An app that does not know the arrows takes none away.
    [InlineData(""","pull":null""", null)]
    [InlineData(""","pull":{"dx":0,"dy":-0.2}""", -0.2)]
    public void TheApp_KeepsAnArrowItLeavesOut_AndClearsItWithNull(string pull, double? expected)
    {
        var stored = new TrainingHold { Id = Guid.NewGuid(), X = 0.5, Y = 0.5, Radius = 0.02, Pull = Arrow(0, 0.1), Squeeze = Arrow(0.1, 0) };
        var body = $$"""{"id":"{{stored.Id}}","x":0.5,"y":0.5,"radius":0.02,"category":"Hand","onKickboard":false{{pull}}}""";

        var sent = JsonSerializer.Deserialize<DeviceTrainingHold>(body, JsonSerializerOptions.Web)!.ToHold(Guid.NewGuid(), stored);

        Assert.Equal(expected, sent.PullDy);
        Assert.Equal(0.1, sent.SqueezeDx);
        Assert.Equal(0.1, DeviceTrainingHold.From(stored).Pull!.Dy);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(double.NaN, 1)]
    public void AnArrowWithoutADirection_IsRefused(double dx, double dy)
    {
        var hold = TrainingLabelSamples.Hold(0.3, 0.3);
        (hold.PullDx, hold.PullDy) = (dx, dy);

        Assert.Throws<TrainingRefusedException>(() => TrainingDraftEdit.Validated(new TrainingDraftChanges([hold], [], [])));
    }

    private static ShapePoint Arrow(double dx, double dy) => new() { Dx = dx, Dy = dy };

    private static double Length(double[] arrow) => Math.Sqrt((arrow[0] * arrow[0]) + (arrow[1] * arrow[1]));
}
