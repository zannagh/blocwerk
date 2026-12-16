// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A create job's result: it names no model id, and its <c>model.sha256</c> is the listed hash of the model it made
/// (<c>place/model.json</c>). An update job's result still names the job's model. What becomes of a create result is in
/// <see cref="ScanCreateProposalTests"/>.
/// </summary>
public sealed class ScanCreateResultTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly ScanJobDocument Job = ScanJobDocument.Create(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new ScanJobPhoto("photos/p01.heic", "p01", 0, 0)], Guid.NewGuid(), DateTimeOffset.UtcNow);

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-create", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ACreateResult_WithoutAModelId_AndTheHashOfItsModel_IsUnpacked()
    {
        var zip = ScanResultZip.Pipeline(Job);
        zip.Unlisted[ScanJobDocument.FileName] = Encoding.UTF8.GetBytes(Job.ToJson());

        var result = await ScanResultUnpacker.UnpackAsync(zip.Write(Zip()), Out(), Job, None);

        Assert.Equal(((Guid?)null, ScanResultZip.Sha(ScanResultZip.CreatedModel)), (result.ModelId, result.ModelSha256));
        Assert.True(File.Exists(Path.Combine(Out(), "place", "model.json")));
    }

    [Theory]
    [InlineData("model-id", "result.json names a 3D model id, but this job makes the wall's first model")]
    [InlineData("other-hash", "result.json's model.sha256 is not the SHA-256 of place/model.json in its files")]
    [InlineData("no-model", "result.json's model.sha256 is not the SHA-256 of place/model.json in its files")]
    [InlineData("model-copy", "The result has a model.json copy, but this job makes the wall's first model")]
    public async Task ACreateResultThatDoesNotCarryItsOwnModel_IsRefused(string spoil, string reason)
    {
        var zip = ScanResultZip.Pipeline(Job);
        switch (spoil)
        {
            case "model-id": zip.Result = r => { r["model"]!["id"] = Guid.NewGuid().ToString(); return r; }; break;
            case "other-hash": zip.Result = r => { r["model"]!["sha256"] = new string('a', 64); return r; }; break;
            case "no-model": zip.Files.Remove(ScanResultChecks.CreatedModelFile); break;
            default: zip.Unlisted[ScanJobDocument.ModelFile] = Encoding.UTF8.GetBytes("{}"); break;
        }

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => ScanResultUnpacker.UnpackAsync(zip.Write(Zip()), Out(), Job, None));

        Assert.StartsWith(reason, refused.Message);
    }

    [Fact]
    public async Task AnUpdateResultWithoutAModelId_IsRefused()
    {
        var update = Job with { ModelId = Guid.NewGuid(), ModelSha256 = new string('b', 64) };
        var zip = ScanResultZip.Pipeline(update);
        zip.Result = r => { r["model"]!.AsObject().Remove("id"); return r; };

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => ScanResultUnpacker.UnpackAsync(zip.Write(Zip()), Out(), update, None));

        Assert.StartsWith("result.json names another 3D model than the job", refused.Message);
    }

    private string Zip() => Path.Combine(dir, $"{Guid.NewGuid():N}.zip");

    private string Out() => Path.Combine(dir, "out");
}
