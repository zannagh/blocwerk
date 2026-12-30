// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Pull;
using Blocwerk.Web.Recognition;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>
/// The real model on its own examples, from the stored hold to the stored suggestion, against what its reference (Python)
/// answered. The model is not in the repository: BLOCWERK_PULL_MODEL_DIR names the folder with the .onnx file and examples/;
/// without it there is nothing to run.
/// </summary>
public sealed class PullModelExamplesTests(ITestOutputHelper output)
{
    [SkippableFact]
    public async Task EveryExample_IsAnsweredAsByTheReference()
    {
        var folder = Environment.GetEnvironmentVariable("BLOCWERK_PULL_MODEL_DIR");
        Skip.If(string.IsNullOrEmpty(folder), "BLOCWERK_PULL_MODEL_DIR is not set");
        using var model = new OnnxPullDirectionModel(
            new RecognitionQueueOptions { ModelsDirectory = folder! }, NullLogger<OnnxPullDirectionModel>.Instance);
        Assert.True(model.IsReady());

        var worst = 0.0;
        var examples = Directory.GetFiles(Path.Combine(folder!, "examples"), "expected.json", SearchOption.AllDirectories).Order().ToList();
        Assert.NotEmpty(examples);
        foreach (var file in examples)
        {
            var example = Path.GetDirectoryName(file)!;
            using var expected = JsonDocument.Parse(await File.ReadAllTextAsync(file));
            var degrees = expected.RootElement.GetProperty("degrees").GetDouble();
            var certainty = expected.RootElement.GetProperty("certainty").GetDouble();

            var (gotDegrees, gotCertainty) = await SuggestAsync(model, example);

            var off = Math.Abs(Math.IEEERemainder(gotDegrees - degrees, 360));
            worst = Math.Max(worst, off);
            output.WriteLine(FormattableString.Invariant(
                $"{Path.GetFileName(example)}: {degrees:F2} degrees expected, {gotDegrees:F2} got, {off:F2} off; certainty {certainty:F2} expected, {gotCertainty:F2} got"));
        }

        Assert.InRange(worst, 0, 1);
    }

    /// <summary>Stores the example's hold on a wall, lets the app suggest its direction, and reads what was stored.</summary>
    private static async Task<(double Degrees, double Certainty)> SuggestAsync(OnnxPullDirectionModel model, string example)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(example, "photo.png"));
        var photo = PullPhoto.TryOpen(bytes)!;
        using var outline = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(example, "outline.json")));
        var ring = Points(outline.RootElement.GetProperty("outer"));
        var (x, y) = (ring.Average(p => p.X) / photo.Width, ring.Average(p => p.Y) / photo.Height);
        List<ShapePoint> Offsets(IEnumerable<(double X, double Y)> points) =>
            [.. points.Select(p => new ShapePoint { Dx = (p.X / photo.Width) - x, Dy = (p.Y / photo.Height) - y })];
        List<List<ShapePoint>> holes = [.. outline.RootElement.GetProperty("holes").EnumerateArray().Select(h => Offsets(Points(h)))];

        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var hold = new Hold { WallId = h.WallId, X = x, Y = y, Radius = 0.03, ShapePoints = Offsets(ring), ShapeHoles = holes.Count > 0 ? holes : null };
        await using (var db = h.CreateContext())
        {
            db.Holds.Add(hold);
            await db.SaveChangesAsync();
        }

        await new PullProposer(model, NullLogger<PullProposer>.Instance).RunAsync(
            _ => Task.FromResult(h.CreateContext()), h.WallId, bytes, [PullQuestion.For(hold, 0)!], null, CancellationToken.None);

        await using var read = h.CreateContext();
        var stored = await read.Holds.AsNoTracking().SingleAsync(s => s.Id == hold.Id);
        var pull = stored.GetProposedPull()!;
        return (Math.Atan2(pull.Dy * photo.Height, pull.Dx * photo.Width) * 180 / Math.PI, stored.ProposedPullCertainty!.Value);
    }

    private static List<(double X, double Y)> Points(JsonElement points) =>
        [.. points.EnumerateArray().Select(p => (p[0].GetDouble(), p[1].GetDouble()))];
}
