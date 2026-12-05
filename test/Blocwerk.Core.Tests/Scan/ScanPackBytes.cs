// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A pack's bytes as a client sends them: the index's length (8 bytes, big-endian), the index, the files.</summary>
internal static class ScanPackBytes
{
    public static byte[] Build(IReadOnlyList<string> names, Dictionary<string, byte[]> files, Func<ScanPackEntry, ScanPackEntry>? change = null)
    {
        long offset = 0;
        var index = new List<ScanPackEntry>();
        foreach (var name in names)
        {
            var entry = new ScanPackEntry(name, offset, files[name].Length, ScanPackageBuilder.Sha(files[name]));
            index.Add(change?.Invoke(entry) ?? entry);
            offset += files[name].Length;
        }

        return Build(index, names.Select(n => files[n]));
    }

    public static byte[] Build(IReadOnlyList<ScanPackEntry> index, IEnumerable<byte[]> bodies)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(index, CapturePackageFiles.Json);
        var head = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(head, json.Length);
        return [.. head, .. json, .. bodies.SelectMany(b => b)];
    }
}
