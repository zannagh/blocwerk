// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// Writes and reads the bundle zip: bundle.json, image.jpg, proposal.json and manifest.json (SHA-256 and size of the
/// other three). The same input gives the same bytes: fixed order, fixed entry times, fixed JSON.
/// </summary>
public static class BundleZip
{
    public const string BundleEntry = "bundle.json";
    public const string ImageEntry = "image.jpg";
    public const string ProposalEntry = "proposal.json";
    public const string ManifestEntry = "manifest.json";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly DateTimeOffset EntryTime = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static byte[] Write(BundleDocument bundle, byte[] image, string proposalJson)
    {
        var files = new List<(string Name, byte[] Bytes)>
        {
            (BundleEntry, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(bundle, Json))),
            (ImageEntry, image),
            (ProposalEntry, Encoding.UTF8.GetBytes(proposalJson)),
        };
        var manifest = files.ToDictionary(f => f.Name, f => new BundleManifestEntry(Convert.ToHexStringLower(SHA256.HashData(f.Bytes)), f.Bytes.LongLength));
        files.Add((ManifestEntry, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest, Json))));

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in files)
            {
                var entry = zip.CreateEntry(name, name == ImageEntry ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                entry.LastWriteTime = EntryTime;
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }

        return output.ToArray();
    }

    /// <summary>The files of a bundle, each checked against the manifest; throws when one does not match.</summary>
    public static IReadOnlyDictionary<string, byte[]> Read(byte[] zipBytes)
    {
        using var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read);
        var files = zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
        if (!files.TryGetValue(ManifestEntry, out var manifestBytes))
        {
            throw new InvalidDataException("The bundle has no manifest.");
        }

        var manifest = JsonSerializer.Deserialize<Dictionary<string, BundleManifestEntry>>(manifestBytes, Json)
            ?? throw new InvalidDataException("The bundle's manifest is empty.");
        foreach (var (name, expected) in manifest)
        {
            if (!files.TryGetValue(name, out var bytes) || Convert.ToHexStringLower(SHA256.HashData(bytes)) != expected.Sha256 || bytes.LongLength != expected.Size)
            {
                throw new InvalidDataException($"{name} does not match the bundle's manifest.");
            }
        }

        return files;
    }
}
