using System.Text;
using Blocwerk.Core.Compute;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The capture pipeline end to end against a fake compute worker: photos → feature reconstruction
/// → import + activation → textures → notification, and every way it can fail.
/// </summary>
public class WallCapturePipelineTests
{
    [Fact]
    public async Task SuccessPath_ImportsAndActivatesTheModel_AndStoresTextures()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Succeeded, capture.Status);
        Assert.Equal(1, capture.Progress);
        Assert.Null(capture.Error);
        var model = await db.WallGeometryModels.SingleAsync();
        Assert.True(model.IsActive);
        Assert.Equal(model.Id, capture.GeometryModelId);
        Assert.Equal(h.Owner.Id, model.CreatedByUserId);
        Assert.StartsWith("In-app capture", model.Notes);

        var textures = await db.WallGeometryTextures.OrderBy(t => t.FacetId).ToListAsync();
        Assert.Equal(["0", "5a"], textures.Select(t => t.FacetId));
        Assert.Equal(-100, textures[0].AMin);
        Assert.Equal(2500, textures[0].BMax);
        Assert.Equal(900, textures[1].AMax);
        Assert.All(textures, t => Assert.NotNull(s.Files.ResolvePhysicalPath(t.StoredPath)));
        Assert.All(textures, t => Assert.True(File.Exists(s.Files.ResolvePhysicalPath(t.StoredPath))));
        Assert.True(File.Exists(s.Files.ResolvePhysicalPath(textures[0].MaskStoredPath!)));
        Assert.Equal(FakeComputeJobClient.MaskPng.LongLength, textures[0].MaskSizeBytes);
        Assert.Null(textures[1].MaskStoredPath);
        Assert.True(File.Exists(s.Files.ResolvePhysicalPath(textures[0].SourceMapStoredPath!)));
        Assert.Equal(FakeComputeJobClient.SourceMap.LongLength, textures[0].SourceMapSizeBytes);
        Assert.Null(textures[1].SourceMapStoredPath);
        await s.Push.Received(1).NotifyWallModelReadyAsync(h.WallId, h.Owner.Id);
    }

    [Fact]
    public async Task PhotosSentForTextures_CarryNoMetadataAtAll()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        var (kind, parts) = Assert.Single(s.Client.MultipartSubmissions, m => m.Kind == "textures");
        Assert.Equal("textures", kind);
        Assert.Equal("geometry", parts[0].Name);
        var photos = parts.Where(p => p.Name == "photos").ToList();
        Assert.Equal(["p01.jpg", "p02.jpg"], photos.Select(p => p.FileName));
        foreach (var photo in photos)
        {
            Assert.Equal(-1, photo.Content.AsSpan().IndexOf("Exif\0\0"u8));
            Assert.Equal(-1, photo.Content.AsSpan().IndexOf(ExifJpeg.GpsLatitudeBytes));
            Assert.Equal(-1, photo.Content.AsSpan().IndexOf(Encoding.ASCII.GetBytes(ExifJpeg.XmpSecret)));
            Assert.Equal(-1, photo.Content.AsSpan().IndexOf("shot at home"u8));
            Assert.Equal(-1, photo.Content.AsSpan().IndexOf("iPhone"u8));
        }
    }

    [Fact]
    public async Task SolveFailure_FailsTheCapture_WithTheServiceReason_AndActivatesNothing()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Client.Terminal["solve-sfm"] = new ComputeJobStatus { Status = ComputeJobStates.Failed, Error = "gravity is underdetermined" };
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Failed, capture.Status);
        Assert.Contains("gravity is underdetermined", capture.Error);
        Assert.Empty(await db.WallGeometryModels.ToListAsync());
        await s.Push.DidNotReceiveWithAnyArgs().NotifyWallModelReadyAsync(default, default);
    }

    [Fact]
    public async Task Unauthorized_FailsWithAKeyHint_ThatNeverContainsTheKey()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Settings.GeometryService.ApiKey = "super-secret-key";
        s.Client.SubmitError = ComputeJobErrors.FromStatus(System.Net.HttpStatusCode.Unauthorized, "start the solve job", null, false);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Failed, capture.Status);
        Assert.Contains("API key", capture.Error);
        Assert.DoesNotContain("super-secret-key", capture.Error);
    }

    [Fact]
    public async Task JobThatNeverFinishes_IsCancelledAfterTheTimeout_AndFailsTheCapture()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Settings.GeometryService.JobTimeout = TimeSpan.FromMilliseconds(50);
        s.Client.NeverFinish.Add("solve-sfm");
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Failed, capture.Status);
        Assert.Contains("took longer than", capture.Error);
        Assert.Single(s.Client.Cancelled);
    }

    [Fact]
    public async Task ABadSourceMap_IsLeftOut_WithoutFailingTheTextures()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Client.Download = name => name.EndsWith("_source.json", StringComparison.Ordinal)
            ? "{\"version\":7}"u8.ToArray()
            : name.EndsWith("_mask.png", StringComparison.Ordinal) ? FakeComputeJobClient.MaskPng : CaptureScenario.TinyJpeg();
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        Assert.Equal(WallCaptureStatus.Succeeded, (await db.WallCaptures.SingleAsync()).Status);
        var textures = await db.WallGeometryTextures.ToListAsync();
        Assert.Equal(2, textures.Count);
        Assert.All(textures, t => Assert.Null(t.SourceMapStoredPath));
        Assert.Contains(textures, t => t.MaskStoredPath is not null);
    }

    [Fact]
    public async Task ABadCoverageMask_IsLeftOut_WithoutFailingTheTextures()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Client.Download = name => name.EndsWith("_mask.png", StringComparison.Ordinal)
            ? "not a png"u8.ToArray()
            : CaptureScenario.TinyJpeg();
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        Assert.Equal(WallCaptureStatus.Succeeded, (await db.WallCaptures.SingleAsync()).Status);
        var textures = await db.WallGeometryTextures.ToListAsync();
        Assert.Equal(2, textures.Count);
        Assert.All(textures, t => Assert.Null(t.MaskStoredPath));
    }

    [Fact]
    public async Task TextureFailure_KeepsTheActiveModel_AndSaysSo()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        s.Client.Terminal["textures"] = new ComputeJobStatus { Status = ComputeJobStates.Failed, Error = "photo p01 is 64x48 but was solved as 48x64" };
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.SucceededWithoutTextures, capture.Status);
        Assert.Contains("is active", capture.Error);
        Assert.True((await db.WallGeometryModels.SingleAsync()).IsActive);
        Assert.Empty(await db.WallGeometryTextures.ToListAsync());
    }

    [Fact]
    public async Task NoServiceConfigured_FailsCleanly_AndStartIsRefused()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        MarkerlessFixture.Enable(s);
        var captureId = await MarkerlessFixture.StartAsync(s);
        s.Client.IsConfigured = false;

        await s.Processor.ProcessAsync(captureId, CancellationToken.None);

        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.SingleAsync();
        Assert.Equal(WallCaptureStatus.Failed, capture.Status);
        Assert.Contains("not configured", capture.Error);
        Assert.False(s.Service.IsComputeConfigured);
        var draft = await s.OpenDraftAsync();
        var problems = await s.Service.StartAsync(draft.CaptureId, null);
        Assert.Contains(problems, p => p.Contains("not configured"));
    }
}
