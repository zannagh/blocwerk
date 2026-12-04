// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// A made-up pipeline output with a <c>viewer/</c> folder: one photo (panel 0,0, 3000 x 2000) with three tiles and three
/// faces (1.4 px, 6.2 px, unmeasured), and a mesh of two pieces. <see cref="Change"/> edits viewer.json before writing.
/// </summary>
internal sealed class ViewerFolderBuilder
{
    public ViewerFolderBuilder(byte[] photo, string name = "IMG_A", int col = 0)
    {
        Manifest = new JsonObject
        {
            ["version"] = 1,
            ["frame"] = "wall model, millimetres",
            ["photos"] = new JsonArray(Photo(name, col, photo)),
            ["mesh"] = new JsonObject
            {
                ["texture"] = "mesh/texture.jpg",
                ["textureWidth"] = 64,
                ["textureHeight"] = 32,
                ["chunks"] = new JsonArray(Chunk(0, [0, 0, -50], [500, 500, 120]), Chunk(1, [500, 0, -50], [1000, 500, 120])),
            },
        };
    }

    public JsonObject Manifest { get; }

    /// <summary>A photo entry with a camera, three faces and three tiles.</summary>
    public static JsonObject Photo(string name, int col, byte[] photo) => new()
    {
        ["name"] = name,
        ["col"] = col,
        ["row"] = 0,
        ["photoSha256"] = Convert.ToHexStringLower(SHA256.HashData(photo)),
        ["width"] = 3000,
        ["height"] = 2000,
        ["camera"] = new JsonObject
        {
            ["f"] = 1594.79, ["cx"] = 1500.0, ["cy"] = 1000.0, ["k1"] = -0.01, ["k2"] = 0.004,
            ["r"] = new JsonArray(1, 0, 0, 0, 1, 0, 0, 0, 1), ["t"] = new JsonArray(0, 0, 3000),
            ["faces"] = new JsonArray(Face("0", 1.4), Face("1", 6.2), Face("2", null)),
        },
        ["tile"] = 1536,
        ["fade"] = new JsonArray(1.5, 3.0),
        ["levels"] = new JsonObject { ["1"] = new JsonArray("0_0", "1_0"), ["2"] = new JsonArray("0_0"), ["4"] = new JsonArray() },
    };

    /// <summary>The bytes of a made-up tile: a WebP header and the tile's own name, so every tile has its own hash.</summary>
    public static byte[] TileBytes(string photo, string level, string cell) =>
        [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8, .. Encoding.ASCII.GetBytes($"{photo}/{level}/{cell}")];

    /// <summary>A whole BWM1 piece of one triangle.</summary>
    public static byte[] ChunkBytes(int seed)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("BWM1"u8);
        writer.Write(3u);
        writer.Write(3u);
        for (var i = 0; i < 6; i++)
        {
            writer.Write((float)seed);
        }

        for (var i = 0; i < 21; i++)
        {
            writer.Write((ushort)(seed + i));
        }

        return stream.ToArray();
    }

    /// <summary>Changes viewer.json before it is written.</summary>
    public ViewerFolderBuilder Change(Action<JsonObject> change)
    {
        change(Manifest);
        return this;
    }

    /// <summary>Writes the folder into a new directory under <paramref name="parent"/>; returns the pipeline folder.</summary>
    public string Write(string parent)
    {
        var root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        var viewer = Path.Combine(root, "viewer");
        foreach (var photo in Manifest["photos"]!.AsArray().Select(p => p!.AsObject()))
        {
            foreach (var (level, cells) in photo["levels"]!.AsObject())
            {
                foreach (var cell in (cells as JsonArray ?? []).OfType<JsonValue>().Select(c => (string)c!))
                {
                    Put(viewer, $"tiles/{photo["name"]}/x{level}/{cell}.webp", TileBytes((string)photo["name"]!, level, cell));
                }
            }
        }

        if (Manifest["mesh"] is JsonObject mesh)
        {
            Put(viewer, (string)mesh["texture"]!, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
            var i = 0;
            foreach (var chunk in mesh["chunks"]!.AsArray())
            {
                Put(viewer, (string)chunk!["file"]!, ChunkBytes(i++));
            }
        }

        Put(viewer, "viewer.json", Encoding.UTF8.GetBytes(Manifest.ToJsonString()));
        return root;
    }

    private static JsonObject Face(string id, double? errorPx) => new()
    {
        ["id"] = id,
        ["errorPx"] = errorPx,
        ["outline"] = new JsonArray(new JsonArray(0, 0), new JsonArray(3000, 0), new JsonArray(3000, 2000)),
    };

    private static JsonObject Chunk(int n, double[] min, double[] max) => new()
    {
        ["file"] = $"mesh/{n}.bwm",
        ["min"] = new JsonArray([.. min.Select(v => (JsonNode)v)]),
        ["max"] = new JsonArray([.. max.Select(v => (JsonNode)v)]),
    };

    private static void Put(string root, string relative, byte[] bytes)
    {
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
