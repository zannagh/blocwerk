// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using System.Text.Json.Nodes;
using Blocwerk.Core.Services.HoldProducts.Shapes;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Files of an accepted size that must not cost more than a moment.</summary>
[Collection(TimingMeasureCollection.Name)]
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

        // On this thread: a wait for a pool thread is no part of the refusal.
        var watch = Stopwatch.StartNew();
        var refused = Record.Exception(() => GlbRewriter.Rewrite(glb));
        watch.Stop();

        Assert.IsType<HoldModelRefusedException>(refused);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");

        // The time does not tell the limit on parts from the later ones; the reason does. Rewrite replaces it.
        var reason = Assert.Throws<HoldModelRefusedException>(() => GlbRewriter.Mesh(glb, default));
        Assert.Contains("too many parts", reason.Message);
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
