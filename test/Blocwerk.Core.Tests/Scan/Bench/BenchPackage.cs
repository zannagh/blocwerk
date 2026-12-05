// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan.Bench;

/// <summary><see cref="ScanPackageBuilder"/>'s package with <c>count</c> depth and confidence maps of 100 kB each.</summary>
internal static class BenchPackage
{
    public static (ScanManifest Manifest, Dictionary<string, byte[]> Files) Build(Guid wallId, int count)
    {
        var (manifest, files) = ScanPackageBuilder.Build(wallId, frames: count * 2, depth: count / 2);
        foreach (var name in files.Keys.Where(n => n.StartsWith("depth/", StringComparison.Ordinal) || n.StartsWith("confidence/", StringComparison.Ordinal)).ToList())
        {
            files[name] = Bytes(100_000, name.GetHashCode(StringComparison.Ordinal));
        }

        var built = manifest with
        {
            Files = files.Select(f => new ScanFileEntry(f.Key, f.Value.Length, ScanPackageBuilder.Sha(f.Value))).ToList(),

            // The builder walks 0.1 m a frame; this many frames would leave the 100 m the server takes.
            Frames = manifest.Frames!.Select((f, i) => f with { Pose = ScanPackageBuilder.Pose(0.001 * i) }).ToList(),
        };
        var problems = ScanManifestValidator.Validate(built, wallId);
        return problems.Count == 0 ? (built, files) : throw new InvalidOperationException(string.Join(" | ", problems.Take(5)));
    }

    public static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }
}
