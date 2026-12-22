// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// A runner knows a scan's photos by number, in the listing, the manifest and the file route; a job from before that gets
/// them under the names its <c>job.json</c> has. The stored files keep the uploaded names.
/// </summary>
public class RunnerPhotoNamesTests
{
    private const string Uploaded = "photos/Annas_room.JPG";

    private const string Numbered = "photos/p01.jpg";

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ARunner_NeverSeesTheUploadedName()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, job, photo) = await ClaimedAsync(h, f, new ScanJobPhoto(Numbered, "p01", 0, 0, Uploaded));

        var (_, listing) = await f.Queue.ScanListingForRunnerAsync(runner, job.Id, None);
        var (_, manifest) = await f.Queue.ScanManifestForRunnerAsync(runner, job.Id, None);
        var (outcome, path, _) = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, Numbered, None);
        var (old, _, _) = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, Uploaded, None);

        Assert.Equal([ScanJobSeed.Depth, Numbered, ScanJobSeed.Video], listing!.Files.Select(x => x.Name));
        Assert.DoesNotContain("annas_room", manifest, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Numbered, manifest);
        Assert.Equal((Encoding.UTF8.GetByteCount(manifest!), ScanJobSeed.Sha(Encoding.UTF8.GetBytes(manifest!))), ((int)listing.ManifestBytes, listing.ManifestSha256));
        Assert.Equal(RunnerJobOutcome.Ok, outcome);
        Assert.Equal(photo.Length, new FileInfo(path!).Length);
        Assert.Equal(new ScanStorage(f.Files).FilePath(job.CaptureId, Uploaded), path);
        Assert.Equal(RunnerJobOutcome.NotYours, old);
    }

    [Fact]
    public async Task AJobFromBeforeTheNumbers_KeepsTheNamesItsRunnerWasGiven()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var (runner, job, _) = await ClaimedAsync(h, f, new ScanJobPhoto(Uploaded, "Annas_room", 0, 0));

        var (_, listing) = await f.Queue.ScanListingForRunnerAsync(runner, job.Id, None);
        var (_, manifest) = await f.Queue.ScanManifestForRunnerAsync(runner, job.Id, None);
        var (outcome, _, _) = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, Uploaded, None);

        Assert.Contains(Uploaded, listing!.Files.Select(x => x.Name));
        Assert.Contains(Uploaded, manifest);
        Assert.Equal(RunnerJobOutcome.Ok, outcome);
    }

    [Fact]
    public async Task HowTheJobNamesItsPhotos_IsAskedOnce_WhileItsFileListIsKept()
    {
        var (tables, job, asked) = (new ScanJobFileTables(), Guid.NewGuid(), 0);
        for (var i = 0; i < 3; i++)
        {
            var files = await tables.GetAsync(
                job,
                () => Task.FromResult<string?>($$"""{"files":[{"name":"{{Uploaded}}","bytes":3,"sha256":"ab"}]}"""),
                numberPhotos: () => ++asked > 0);

            Assert.Equal(Uploaded, files[Numbered].Name);
        }

        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheManifest_ChangesOnlyInThePhotosNames()
    {
        const string manifest = """
            {"a":1.50,"files":[{"name":"photos/X_1.HEIC","bytes":3},{"name":"video/X_1.mov"}],"panelPhotos":[{"file":"photos/x_1.heic","col":0}],
             "new":{"cover":"X_1.HEIC","text":"grün 1e3","n":null,"b":true,"big":12345678901234567890}}
            """;

        var sent = ScanPhotoNames.InManifest(manifest, ScanPhotoNames.Numbered(["photos/X_1.HEIC", "video/X_1.mov"]));

        var expected = manifest.Replace("X_1.HEIC", "p01.heic").Replace("x_1.heic", "p01.heic");
        Assert.Equal(string.Concat(expected.Split('\n').Select(l => l.Trim())), sent);
    }

    [Fact]
    public void NamesThatDifferOnlyInCase_GetTheirOwnNumbers()
    {
        var names = ScanPhotoNames.Numbered(["photos/a.HEIC", "photos/A.heic"]);

        var sent = JsonNode.Parse(ScanPhotoNames.InManifest("""["photos/a.HEIC","photos/A.heic"]""", names))!.AsArray();

        Assert.Equal(["photos/p01.heic", "photos/p02.heic"], sent.Select(n => (string)n!));
    }

    [Fact]
    public void TheRunnersJob_HasNeitherTheUploadedNamesNorWhoAsked()
    {
        var job = ScanJobDocument.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new ScanJobPhoto(Numbered, "p01", 0, 0, Uploaded)], Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Equal(job.Photos, ScanJobDocument.Parse(job.ToJson()).Photos);
        Assert.DoesNotContain("Annas_room", job.ForRunner().ToJson());
        Assert.DoesNotContain(job.RequestedBy.ToString(), job.ForRunner().ToJson());
    }

    private static async Task<(GpuRunner Runner, GpuJob Job, byte[] Photo)> ClaimedAsync(WallTestHarness h, RunnerFixture f, ScanJobPhoto photo)
    {
        var (runner, _) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var bytes = ExifJpeg.Build([0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9]);
        var job = await ScanJobSeed.AddAsync(f, h.WallId, photo: (Uploaded, bytes));
        new ScanJobFiles(f.Files).Keep(ScanJobDocument.Create(job.Id, job.CaptureId, h.WallId, [photo], h.Owner.Id, DateTimeOffset.UtcNow));
        Assert.NotNull(await f.Queue.ClaimAsync(runner, TimeSpan.Zero, null, None));
        return (runner, job, bytes);
    }
}
