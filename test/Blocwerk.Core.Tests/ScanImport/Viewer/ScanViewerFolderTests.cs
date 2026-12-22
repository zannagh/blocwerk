// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>Reading the pipeline's <c>viewer/</c> folder: what is taken as it is, and what refuses the whole folder.</summary>
public sealed class ScanViewerFolderTests : IDisposable
{
    private static readonly byte[] PhotoBytes = [0xFF, 0xD8, 0xFF, 7];

    private static readonly Dictionary<string, Action<JsonObject>> ManifestBreaks = new()
    {
        ["tile listed twice"] = m => Levels(m)["2"]!.AsArray().Add("0_0"),
        ["tile name with a leading zero"] = m => Levels(m)["2"] = new JsonArray("00_0"),
        ["tile outside the photo"] = m => Levels(m)["1"]!.AsArray().Add("2_0"),
        ["unknown level"] = m => Levels(m)["3"] = new JsonArray("0_0"),
        ["piece outside the folder"] = m => m["mesh"]!["chunks"]![1]!["file"] = "../outside.bwm",
        ["inside-out box"] = m => m["mesh"]!["chunks"]![0]!["max"] = new JsonArray(-1, 500, 120),
        ["two photos on one panel"] = m => m["photos"]!.AsArray().Add(ViewerFolderBuilder.Photo("IMG_B", 0, [9])),
        ["no panel position"] = m => Photo(m).Remove("col"),
        ["photo hash not hex"] = m => Photo(m)["photoSha256"] = new string('z', 64),
        ["face with two points"] = m => Photo(m)["camera"]!["faces"]![1]!["outline"] = new JsonArray(new JsonArray(0, 0), new JsonArray(9, 9)),
        ["face with a negative error"] = m => Photo(m)["camera"]!["faces"]![1]!["errorPx"] = -1,
        ["camera without rotation"] = m => Photo(m)["camera"]!["r"] = new JsonArray(1, 0, 0),
        ["photo name with a slash"] = m => Photo(m)["name"] = "a/b",
        ["version 2"] = m => m["version"] = 2,
        ["fade to 20"] = m => Photo(m)["fade"] = new JsonArray(1.5, 20),
        ["tile of 8192 px"] = m => Photo(m)["tile"] = 8192,
        ["level that is null"] = m => Levels(m)["2"] = null,
        ["level with a null tile"] = m => Levels(m)["2"] = new JsonArray((JsonNode?)null),
    };

    private static readonly Dictionary<string, Action<string>> FileBreaks = new()
    {
        ["tile missing"] = v => File.Delete(Path.Combine(v, "tiles/IMG_A/x1/1_0.webp")),
        ["tile not WebP"] = v => File.WriteAllBytes(Path.Combine(v, "tiles/IMG_A/x1/0_0.webp"), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]),
        ["tile too large"] = v => File.WriteAllBytes(Path.Combine(v, "tiles/IMG_A/x1/0_0.webp"), [.. "RIFF\0\0\0\0WEBP"u8, .. new byte[400_000]]),
        ["piece cut short"] = v => File.WriteAllBytes(Path.Combine(v, "mesh/1.bwm"), ViewerFolderBuilder.ChunkBytes(1)[..^2]),
        ["texture not JPEG"] = v => File.WriteAllBytes(Path.Combine(v, "mesh/texture.jpg"), [1, 2, 3]),
        ["tile is a link"] = v =>
        {
            File.Delete(Path.Combine(v, "tiles/IMG_A/x1/1_0.webp"));
            File.CreateSymbolicLink(Path.Combine(v, "tiles/IMG_A/x1/1_0.webp"), Path.Combine(v, "tiles/IMG_A/x1/0_0.webp"));
        },
        ["tile folder is a link"] = v =>
        {
            Directory.Move(Path.Combine(v, "tiles/IMG_A/x2"), Path.Combine(v, "elsewhere"));
            Directory.CreateSymbolicLink(Path.Combine(v, "tiles/IMG_A/x2"), Path.Combine(v, "elsewhere"));
        },
    };

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-viewer-folder", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void AGoodFolder_IsRead_WithEveryFaceAsWritten()
    {
        var folder = ScanViewerFolder.Load(new ViewerFolderBuilder(PhotoBytes).Write(dir))!;

        var photo = Assert.Single(folder.Manifest.Photos);
        Assert.Equal((0, 0), (photo.Col, photo.Row));
        Assert.Equal(3, ScanViewerFolder.Tiles(photo).Count());
        var faces = photo.Camera!.Faces!;
        Assert.Equal(new double?[] { 1.4, 6.2, null }, faces.Select(f => f.ErrorPx));
        Assert.Equal(new[] { true, false, false }, faces.Select(f => f.Lens));
        Assert.Equal(2, folder.Manifest.Mesh!.Chunks.Count);
    }

    [Fact]
    public void WithoutViewerJson_ThereIsNothingToImport()
    {
        var root = new ViewerFolderBuilder(PhotoBytes).Write(dir);
        File.Delete(Path.Combine(root, "viewer", "viewer.json"));

        Assert.Null(ScanViewerFolder.Load(root));
    }

    [SkippableFact]
    public void TheRealPlace3Folder_IsRead()
    {
        var viewer = Environment.GetEnvironmentVariable(ScanViewerRealData.ViewerVar);
        Skip.If(string.IsNullOrEmpty(viewer) || !Directory.Exists(viewer), ScanViewerRealData.SkipReason);

        var folder = ScanViewerFolder.LoadViewer(viewer)!;

        Assert.Equal(new[] { "IMG_5230", "IMG_5231" }, folder.Manifest.Photos.Select(p => p.Name));
        Assert.Equal(new[] { 99, 86 }, folder.Manifest.Photos.Select(p => ScanViewerFolder.Tiles(p).Count()));
        Assert.Equal(212, folder.Manifest.Mesh!.Chunks.Count);
        var side = folder.Manifest.Photos[1].Camera!.Faces!.Single(f => f.Id == "1");
        Assert.Equal((6.2, false), (side.ErrorPx, side.Lens));
    }

    [Theory]
    [InlineData("tile missing")]
    [InlineData("tile listed twice")]
    [InlineData("tile name with a leading zero")]
    [InlineData("tile outside the photo")]
    [InlineData("tile not WebP")]
    [InlineData("tile too large")]
    [InlineData("unknown level")]
    [InlineData("piece cut short")]
    [InlineData("piece outside the folder")]
    [InlineData("texture not JPEG")]
    [InlineData("inside-out box")]
    [InlineData("two photos on one panel")]
    [InlineData("no panel position")]
    [InlineData("photo hash not hex")]
    [InlineData("face with two points")]
    [InlineData("face with a negative error")]
    [InlineData("camera without rotation")]
    [InlineData("photo name with a slash")]
    [InlineData("version 2")]
    [InlineData("fade to 20")]
    [InlineData("tile of 8192 px")]
    [InlineData("level that is null")]
    [InlineData("level with a null tile")]
    [InlineData("tile is a link")]
    [InlineData("tile folder is a link")]
    public void ABrokenFolder_IsRefusedWhole(string broken)
    {
        var root = Break(broken);

        var refusal = Assert.Throws<UserFacingException>(() => ScanViewerFolder.Load(root));

        Assert.StartsWith("The scan's viewer folder is not usable", refusal.Message);
    }

    private static JsonObject Photo(JsonObject manifest) => manifest["photos"]![0]!.AsObject();

    private static JsonObject Levels(JsonObject manifest) => Photo(manifest)["levels"]!.AsObject();

    private string Break(string broken)
    {
        var builder = new ViewerFolderBuilder(PhotoBytes);
        if (ManifestBreaks.TryGetValue(broken, out var change))
        {
            builder.Change(change);
        }

        var root = builder.Write(dir);
        if (FileBreaks.TryGetValue(broken, out var damage))
        {
            damage(Path.Combine(root, "viewer"));
        }

        return root;
    }
}
