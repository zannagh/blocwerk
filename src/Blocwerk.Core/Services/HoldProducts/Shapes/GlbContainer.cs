// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>The binary glTF container: a header, the JSON chunk and one binary chunk, nothing else.</summary>
internal static class GlbContainer
{
    private const int Magic = 0x46546C67;
    private const int JsonChunk = 0x4E4F534A;
    private const int BinChunk = 0x004E4942;

    public static (JsonDocument Json, ReadOnlyMemory<byte> Bin) Read(byte[] glb)
    {
        var at = glb.AsSpan();
        if (at.Length < 28 || Int(at, 0) != Magic || Int(at, 4) != 2 || Int(at, 8) != at.Length || Int(at, 16) != JsonChunk)
        {
            throw Refused();
        }

        var jsonLength = Int(at, 12);
        if (jsonLength <= 0 || jsonLength > GlbLimits.MaxJsonBytes || jsonLength > at.Length - 28)
        {
            throw Refused();
        }

        var binAt = 20 + jsonLength;
        var binLength = Int(at, binAt);
        if (Int(at, binAt + 4) != BinChunk || binLength != at.Length - binAt - 8)
        {
            throw Refused();
        }

        var json = JsonDocument.Parse(glb.AsMemory(20, jsonLength), new JsonDocumentOptions { MaxDepth = 16 });
        return (json, glb.AsMemory(binAt + 8, binLength));
    }

    public static byte[] Write(string json, ReadOnlySpan<byte> bin)
    {
        var text = Encoding.UTF8.GetBytes(json);
        var jsonLength = Padded(text.Length);
        var binLength = Padded(bin.Length);
        var glb = new byte[28 + jsonLength + binLength];
        var at = glb.AsSpan();
        Put(at, 0, Magic);
        Put(at, 4, 2);
        Put(at, 8, glb.Length);
        Put(at, 12, jsonLength);
        Put(at, 16, JsonChunk);
        at.Slice(20, jsonLength).Fill((byte)' ');
        text.CopyTo(at[20..]);
        Put(at, 20 + jsonLength, binLength);
        Put(at, 24 + jsonLength, BinChunk);
        bin.CopyTo(at[(28 + jsonLength)..]);
        return glb;
    }

    public static int Padded(int length) => (length + 3) / 4 * 4;

    public static HoldModelRefusedException Refused(string why = "That file is not a 3D model we can read.") => new(why);

    private static int Int(ReadOnlySpan<byte> from, int offset) => BinaryPrimitives.ReadInt32LittleEndian(from[offset..]);

    private static void Put(Span<byte> to, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(to[offset..], value);
}
