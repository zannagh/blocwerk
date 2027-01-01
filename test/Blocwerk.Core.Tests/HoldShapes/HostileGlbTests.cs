// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Services.HoldProducts.Shapes;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Files of an accepted size that must not cost more than a moment.</summary>
public sealed class HostileGlbTests
{
    [Fact]
    public void ManyNodesSharingManyParts_AreRefusedAtOnce()
    {
        var glb = TestGlb.Make(json =>
        {
            var part = json["meshes"]![0]!["primitives"]![0]!.ToJsonString();
            json["meshes"]![0]!["primitives"] = new JsonArray([.. Enumerable.Range(0, 800).Select(_ => JsonNode.Parse(part))]);
            json["nodes"] = new JsonArray([.. Enumerable.Range(0, 256).Select(_ => (JsonNode)new JsonObject { ["mesh"] = 0 })]);
            json["scenes"]![0]!["nodes"] = new JsonArray([.. Enumerable.Range(0, 256).Select(n => (JsonNode)n)]);
        });

        var rewrite = Task.Run(() => Record.Exception(() => GlbRewriter.Rewrite(glb)));

        Assert.True(rewrite.Wait(TimeSpan.FromSeconds(1)), "Still reading after a second.");
        Assert.IsType<HoldModelRefusedException>(rewrite.Result);
    }

    [Fact]
    public void MoreThan256Parts_AreRefused()
    {
        var glb = TestGlb.Make(json =>
        {
            var part = json["meshes"]![0]!["primitives"]![0]!.ToJsonString();
            json["meshes"]![0]!["primitives"] = new JsonArray([.. Enumerable.Range(0, 257).Select(_ => JsonNode.Parse(part))]);
        });

        Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(glb));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnAttributeOfAnotherLengthThanThePoints_IsRefused(int accessor)
    {
        var glb = TestGlb.Make(json => json["accessors"]![accessor]!["count"] = 2);

        Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Rewrite(glb));
    }
}
