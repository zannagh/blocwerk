// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using static Blocwerk.Core.Tests.RecognitionApiSupport;

namespace Blocwerk.Core.Tests;

/// <summary>The hold detector's source goes with the model file wherever a runner gets it, and only with a file the app knows.</summary>
public sealed class DetectorSourceTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("blocwerk-detector-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(dir, recursive: true);

    [Theory]
    [InlineData("climbingcrux.onnx", true)]
    [InlineData("blocwerk-holds-2026-12-29-l.onnx", true)]
    [InlineData("blocwerk-holds-2026-12-29-m.onnx", true)]
    [InlineData("my-own.onnx", false)]
    [InlineData("blocwerk-holds-mine.onnx", false)]
    public async Task AHoldsBundle_NamesTheSourceInItsJob_AndHasNoFurtherFile(string name, bool named)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h, new GpuRunnerOptions { ClaimWait = TimeSpan.Zero });
        var photo = await f.Files.SaveAsync(CaptureScenario.TinyJpeg(0), ".jpg", CancellationToken.None);

        var bundle = await RunnerHoldsBundle.StoreAsync(
            f.Files, Model(name), new HoldDetectionTilingSettings(), [("p00", photo)], long.MaxValue, CancellationToken.None);

        using var zip = ZipFile.OpenRead(f.Files.ResolvePhysicalPath(bundle.Stored)!);
        Assert.Equal(["holds-job.json", "model.onnx", "photos/p00.jpg"], zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        using var job = JsonDocument.Parse(zip.GetEntry(RunnerHoldsBundle.JobFile)!.Open());
        Assert.Equal(1, job.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(named, job.RootElement.TryGetProperty("modelSource", out var source));
        if (name == "climbingcrux.onnx")
        {
            Assert.Contains("https://github.com/mkurc1/climbingcrux_model", source.GetString(), StringComparison.Ordinal);
            Assert.Contains(MitTextInTheNotices(), source.GetString()!.ReplaceLineEndings("\n"), StringComparison.Ordinal);
            Assert.Contains("metadata names Ultralytics as the author", source.GetString(), StringComparison.Ordinal);
            Assert.Contains("AGPL-3.0", source.GetString(), StringComparison.Ordinal);
            Assert.Contains(DetectorSource.NoticesUrl, source.GetString(), StringComparison.Ordinal);
        }
        else if (named)
        {
            var text = source.GetString()!.ReplaceLineEndings("\n");
            Assert.StartsWith($"Hold detector {name},", text, StringComparison.Ordinal);
            Assert.Contains($"LibreYOLO26{name[^6]}-obj365", text, StringComparison.Ordinal);
            Assert.Contains("no licence is stated", text, StringComparison.Ordinal);
            Assert.Contains("Apache License", text, StringComparison.Ordinal);
            Assert.Contains("END OF TERMS AND CONDITIONS", text, StringComparison.Ordinal);
            Assert.DoesNotContain("AGPL", text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("climbingcrux.onnx", true)]
    [InlineData("blocwerk-holds-2026-12-29-l.onnx", true)]
    [InlineData("blocwerk-holds-2026-12-29-m.onnx", true)]
    [InlineData("my-own.onnx", false)]
    [InlineData("blocwerk-holds-mine.onnx", false)]
    public async Task ADownloadedModel_LinksToItsLicence(string name, bool named)
    {
        var sha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(Model(name))));
        using var h = new WallTestHarness();
        using var r = await RecognitionFixture.CreateAsync(h, Options(modelsDirectory: dir));
        await RegisterInstanceAsync(r, r.Options);
        await using var host = await RunnerApiTestHost.StartAsync(r.Runners, r.Queue);

        var answer = await host.SendAsync(HttpMethod.Get, $"{Api}/models/{sha}", InstanceKey);

        Assert.True(answer.IsSuccessStatusCode);
        Assert.Equal(named, answer.Headers.TryGetValues("Link", out var links));
        Assert.Equal(DetectorSource.LicenceLinkOf(name), links?.Single());
        if (named)
        {
            var title = name == "climbingcrux.onnx" ? "Ultralytics, AGPL-3.0" : $"LibreYOLO26{name[^6]}-obj365: Apache-2.0";
            Assert.StartsWith($"<{DetectorSource.NoticesUrl}>; rel=\"license\"", links!.Single(), StringComparison.Ordinal);
            Assert.Contains(title, links!.Single(), StringComparison.Ordinal);
        }
    }

    // The block in THIRD-PARTY-NOTICES.md, so the two never differ.
    private static string MitTextInTheNotices()
    {
        var notices = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "THIRD-PARTY-NOTICES.md")).ReplaceLineEndings("\n");
        var text = notices.Split("```text\n")[1].Split("\n```")[0];
        Assert.StartsWith("MIT License\n\nCopyright (c) 2024 Michał Kurcewicz", text, StringComparison.Ordinal);
        return text;
    }

    private string Model(string name)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        return path;
    }
}
