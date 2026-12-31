// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Core.Capture.FollowUp;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Tests;

/// <summary>Nobody adds a way to process a wall's photo without saying what "only my own runners" does to it.</summary>
public partial class OwnRunnersPhotoInventoryTests
{
    [Fact]
    public void EveryPlaceThatReadsAPicture_HasADecision()
    {
        string[] lists =
        [
            OwnRunnersPhotoInventory.OwnRunner, OwnRunnersPhotoInventory.SwitchedOff,
            OwnRunnersPhotoInventory.Plumbing, OwnRunnersPhotoInventory.NotALook,
        ];
        var decided = lists.SelectMany(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Order(StringComparer.Ordinal).ToList();

        var found = Sources().Select(f => (f.Name, Hits: Readers(f.Path))).Where(f => f.Hits.Length > 0)
            .Select(f => $"{f.Name}={f.Hits}").Order(StringComparer.Ordinal).ToList();

        var undecided = found.Except(decided).ToList();
        var stale = decided.Except(found).ToList();
        Assert.True(
            undecided.Count == 0 && stale.Count == 0,
            "Decide in OwnRunnersPhotoInventory what 'only my own runners' does (and make the code do it). "
            + $"Not decided: {string.Join(", ", undecided)}. Listed but gone: {string.Join(", ", stale)}.");
    }

    [Fact]
    public void EveryKindOfJob_HasADecision()
    {
        // Each of these goes to own runners only: the claim rules exclude everybody else for such a wall.
        Assert.Equal(
            ["detect-holds@2", "markers", "match-panels", "outline-holds", "presence", "texture-match"],
            Constants(typeof(RecognitionKinds)).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["DetectHolds", "ProcessScan", "RegisterPanels", "Splat", "SplatFinish", "SplatPrepare", "Textures"],
            Enum.GetNames<GpuJobKind>().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryStepAfterACapture_HasADecision()
    {
        // Own runner: place holds, find proposals. Off: refine footprints. The rest reads the 3D model, not a photo.
        Assert.Equal(
            [
                "CoverageReportFollowUpStep", "DetectVolumesFollowUpStep", "FindHoldProposalsFollowUpStep",
                "MeasureProtrusionFollowUpStep", "PlaceHoldsFollowUpStep", "RefineFootprintsFollowUpStep",
                "SuggestHoldLinksFollowUpStep",
            ],
            typeof(ICaptureFollowUpStep).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(ICaptureFollowUpStep).IsAssignableFrom(t))
                .Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

    private static IEnumerable<(string Name, string Path)> Sources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "Blocwerk.Core", "Blocwerk.Core.csproj")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var src = Path.Combine(root.FullName, "src");
        return Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(p => p.EndsWith(".cs", StringComparison.Ordinal) || p.EndsWith(".razor", StringComparison.Ordinal))
            .Select(p => (Name: Path.GetRelativePath(src, p).Replace('\\', '/'), Path: p))
            .Where(f => !f.Name.Split('/').Any(part => part is "bin" or "obj" or "Migrations" or "wwwroot" or "node_modules"))
            .Select(f => (f.Name.Replace("Blocwerk.", string.Empty, StringComparison.Ordinal), f.Path));
    }

    // Each reader by name, so that one swapped for another does not pass.
    private static string Readers(string path) => string.Join('+', File.ReadLines(path)
        .Where(line => line.TrimStart() is var start && !start.StartsWith("//", StringComparison.Ordinal)
                       && !start.StartsWith('*') && !start.StartsWith("@*", StringComparison.Ordinal))
        .SelectMany(line => Looks().Matches(line).Select(m => m.Value.TrimEnd('(').Replace(" ", string.Empty, StringComparison.Ordinal)))
        .GroupBy(reader => reader, StringComparer.Ordinal)
        .OrderBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => $"{g.Key}:{g.Count()}"));

    [GeneratedRegex(
        @"\b(?:DetectHoldsAsync|DetectRemoteAsync|DetectInAppAsync|DetectAsync|OutlineAsync|OpenSession|OpenPhoto|AlignAsync"
        + @"|AlignNormalizedAsync|EnrichSafelyAsync|ScoreAsync|MatchAsync|MatchCarry|OutlineInBackgroundAsync|OpenQueued)\("
        + @"|PullPhoto\.TryOpen\(|Cv2\.ImRead"
        + @"|\b(?:overlapMatcher|matcher)\.Match\(|\bprobe\.Score\(|\bpresenceProbe\.Score\("
        + @"|SKBitmap\.Decode|SKImage\.FromEncodedData|SKCodec\.Create|Cv2\.ImDecode|Mat\.FromImageData|new InferenceSession"
        + @"|\b\w*[Pp]roposer\.PlanAsync\(|\bcolors\.PlanAsync\(|\bsession\.Match\(|HoldPhotoPixels\.TryOpen|CaptureFrameSharpness\.Score|\b(?:computeClients|clients)\.Get\("
        + @"|new ProcessStartInfo|CaptureToolProcess\.RunAsync|IHybridZoomService|pullProposer\.RunAsync|PickAsync\(panels")]
    private static partial Regex Looks();
}
