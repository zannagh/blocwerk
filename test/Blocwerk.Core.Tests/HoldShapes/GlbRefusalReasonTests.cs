// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Services.HoldProducts.Shapes;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>A refused model says why; only a file that can't be read at all gets the general sentence.</summary>
public sealed class GlbRefusalReasonTests
{
    private const string General = "That file is not a 3D model we can read.";

    private static readonly Dictionary<string, (Action<JsonObject> Change, string Reason)> Cases = new()
    {
        ["compressed"] = (
            j => j["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression"),
            "The model needs something this site can't show. Export it without compression."),
        ["a file elsewhere"] = (
            j => j["images"]![0] = new JsonObject { ["uri"] = "https://example.org/x.png" },
            "The model has to be one file, with nothing kept elsewhere."),
        ["lines"] = (j => Primitive(j)["mode"] = 1, "The model may only be made of triangles."),
        ["no triangles"] = (j => j["meshes"]![0]!["primitives"] = new JsonArray(), "The model has no surface."),
        ["too many points"] = (
            j => j["accessors"]![0]!["count"] = int.MaxValue,
            "The model has too many points. Export a simpler one."),
        ["no points"] = (j => j["accessors"]![0]!["count"] = 0, General),
        ["half a triangle"] = (j => j["accessors"]![3]!["count"] = 2, General),
        ["a wrong type"] = (j => j["accessors"] = "none", General),
        ["an index to nothing"] = (j => Primitive(j)["indices"] = 99, General),
    };

    public static TheoryData<string> Names => new(Cases.Keys);

    [Theory]
    [MemberData(nameof(Names))]
    public void SaysTheReason(string what)
    {
        var (change, reason) = Cases[what];

        var refused = Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(TestGlb.Make(change)));

        Assert.Equal(reason, refused.Message);
    }

    [Fact]
    public void SaysThereAreTooManyParts()
    {
        var glb = TestGlb.Make(j =>
        {
            var part = Primitive(j).ToJsonString();
            j["meshes"]![0]!["primitives"] = new JsonArray([.. Enumerable.Range(0, 257).Select(_ => JsonNode.Parse(part))]);
        });

        var refused = Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(glb));

        Assert.Equal("The model is made of too many parts.", refused.Message);
    }

    [Fact]
    public void SaysAPointHasNoPosition()
    {
        var refused = Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(TestGlb.Make(size: float.NaN)));

        Assert.Equal("Some points in the model have no position. Export it again.", refused.Message);
    }

    // The upload is under the limit; drawn twice, what would be stored is not.
    [Fact]
    public void SaysTheStoredModelWouldBeTooLarge()
    {
        const int Points = 99_999;
        var json = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0" },
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0, 1) }),
            ["nodes"] = new JsonArray(new JsonObject { ["mesh"] = 0 }, new JsonObject { ["mesh"] = 0 }),
            ["meshes"] = new JsonArray(new JsonObject
            {
                ["primitives"] = new JsonArray(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = 0, ["NORMAL"] = 0 },
                }),
            }),
            ["accessors"] = new JsonArray(
                new JsonObject { ["bufferView"] = 0, ["componentType"] = 5126, ["count"] = Points, ["type"] = "VEC3" }),
            ["bufferViews"] = new JsonArray(new JsonObject { ["buffer"] = 0, ["byteLength"] = Points * 12 }),
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = Points * 12 }),
        };
        var glb = TestGlb.Pack(json.ToJsonString(), new byte[Points * 12]);

        Assert.True(glb.Length < GlbLimits.MaxBytes);
        Assert.Throws<HoldModelTooLargeException>(() => GlbRewriter.Rewrite(glb));
    }

    private static JsonNode Primitive(JsonObject json) => json["meshes"]![0]!["primitives"]![0]!;
}
