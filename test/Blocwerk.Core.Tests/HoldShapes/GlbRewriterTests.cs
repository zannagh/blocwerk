// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using SkiaSharp;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>What the server keeps of an uploaded model, and what it refuses.</summary>
public sealed class GlbRewriterTests
{
    private static readonly Dictionary<string, Func<byte[]>> HostileCases = new()
    {
        ["not a glb"] = () => [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13],
        ["wrong length"] = () => [.. TestGlb.Make(), 0, 0, 0, 0],
        ["broken json"] = () => TestGlb.Pack("{\"asset\":", []),
        ["deep json"] = () => TestGlb.Pack("{\"a\":" + new string('[', 5000) + new string(']', 5000) + "}", []),
        ["a file elsewhere"] = () => TestGlb.Make(j => j["buffers"]![0]!["uri"] = "file:///etc/passwd"),
        ["a picture elsewhere"] = () => TestGlb.Make(j => j["images"]![0] = new JsonObject { ["uri"] = "https://example.org/x.png" }),
        ["an unknown extension"] = () => TestGlb.Make(j => j["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression")),
        ["a huge count"] = () => TestGlb.Make(j => j["accessors"]![0]!["count"] = int.MaxValue),
        ["more points than there are bytes"] = () => TestGlb.Make(j => j["accessors"]![0]!["count"] = 1000),
        ["a view past the end"] = () => TestGlb.Make(j => j["bufferViews"]![0]!["byteLength"] = 1_000_000_000),
        ["a negative offset"] = () => TestGlb.Make(j => j["bufferViews"]![0]!["byteOffset"] = -4),
        ["a node in a circle"] = () => TestGlb.Make(j => j["nodes"]![0]!["children"] = new JsonArray(0)),
        ["a mesh many times over"] = () => TestGlb.Make(
            j => j["scenes"]![0]!["nodes"] = new JsonArray([.. Enumerable.Range(0, 5000).Select(_ => (JsonNode)0)])),
        ["an index past the points"] = () => TestGlb.Make(indices: [0, 1, 7]),
        ["a point that is nowhere"] = () => TestGlb.Make(size: float.NaN),
        ["no triangles"] = () => TestGlb.Make(j => j["meshes"]![0]!["primitives"] = new JsonArray()),
        ["lines"] = () => TestGlb.Make(j => j["meshes"]![0]!["primitives"]![0]!["mode"] = 1),
        ["a picture that is none"] = () => TestGlb.Make(texture: [1, 2, 3, 4]),
        ["a picture too large"] = () => TestGlb.Make(texture: TestGlb.Jpeg(5000, SKColors.Red)),
        ["a wrong type"] = () => TestGlb.Make(j => j["accessors"] = "none"),
    };

    public static TheoryData<string> Hostile => new(HostileCases.Keys);

    [Fact]
    public void KeepsGeometryAndTexture_AndNothingElse()
    {
        var stored = GlbRewriter.Rewrite(TestGlb.Make());
        var text = Encoding.UTF8.GetString(stored);

        Assert.DoesNotContain("SecretPhone", text);
        Assert.DoesNotContain("kitchen", text);
        Assert.DoesNotContain("extras", text);
        var json = Json(stored);
        Assert.Single(json["meshes"]!.AsArray());
        Assert.Single(json["materials"]!.AsArray());
        Assert.Single(json["images"]!.AsArray());
        Assert.Equal(3, json["accessors"]![0]!["count"]!.GetValue<int>());
    }

    [Fact]
    public void IsTheSameForTheSameModel() => Assert.Equal(GlbRewriter.Rewrite(TestGlb.Make()), GlbRewriter.Rewrite(TestGlb.Make()));

    [Fact]
    public void AStoredModel_IsTakenAgain() => Assert.NotEmpty(GlbRewriter.Rewrite(GlbRewriter.Rewrite(TestGlb.Make())));

    [Fact]
    public void ANodesPlace_IsAppliedToItsPoints()
    {
        var stored = GlbRewriter.Rewrite(TestGlb.Make(j => j["nodes"]![0]!["translation"] = new JsonArray(1, 0, 0)));

        Assert.Equal(1f, Json(stored)["accessors"]![0]!["min"]![0]!.GetValue<float>());
    }

    [Fact]
    public void ABigTexture_IsScaledDown()
    {
        var stored = GlbRewriter.Rewrite(TestGlb.Make(texture: TestGlb.Jpeg(3000, SKColors.Blue)));
        var json = Json(stored);
        var view = json["bufferViews"]![json["images"]![0]!["bufferView"]!.GetValue<int>()]!;
        var bin = 28 + BinaryPrimitives.ReadInt32LittleEndian(stored.AsSpan(12));
        var image = stored.AsSpan(bin + view["byteOffset"]!.GetValue<int>(), view["byteLength"]!.GetValue<int>()).ToArray();
        using var decoded = SKBitmap.Decode(image);

        Assert.Equal(2048, decoded.Width);
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void Refuses(string what)
    {
        var refused = Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(HostileCases[what]()));

        Assert.EndsWith(".", refused.Message);
    }

    [Fact]
    public void RefusesMoreThanFiveMegabytes() =>
        Assert.Throws<HoldModelTooLargeException>(() => GlbRewriter.Rewrite(new byte[(5 * 1024 * 1024) + 1]));

    private static JsonNode Json(byte[] glb) =>
        JsonNode.Parse(Encoding.UTF8.GetString(glb, 20, BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12))))!;
}
