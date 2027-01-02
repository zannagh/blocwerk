// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>
/// The numbers of an uploaded model. Every offset, length and count is checked against the bytes that are there before
/// anything is read or memory is taken.
/// </summary>
internal sealed class GlbAccessors
{
    private const int Float = 5126;
    private const int UnsignedByte = 5121;
    private const int UnsignedShort = 5123;
    private const int UnsignedInt = 5125;

    // Read into arrays once: indexing a JSON array walks it.
    private readonly JsonElement[] accessors;
    private readonly JsonElement[] views;
    private readonly ReadOnlyMemory<byte> bin;
    private readonly CancellationToken ct;

    public GlbAccessors(JsonElement root, ReadOnlyMemory<byte> bin, CancellationToken ct)
    {
        (this.bin, this.ct) = (bin, ct);
        accessors = [.. root.GetProperty("accessors").EnumerateArray()];
        views = [.. root.GetProperty("bufferViews").EnumerateArray()];
        var buffers = root.GetProperty("buffers");
        if (buffers.GetArrayLength() != 1 || buffers[0].TryGetProperty("uri", out _)
            || buffers[0].GetProperty("byteLength").GetInt64() > bin.Length)
        {
            throw GlbContainer.Refused("The model has to be one file, with nothing kept elsewhere.");
        }
    }

    /// <summary>How many entries an accessor has.</summary>
    public int Count(int index)
    {
        var count = accessors[index].GetProperty("count").GetInt32();
        return count switch
        {
            > GlbLimits.MaxIndices => throw GlbContainer.Refused("The model has too many points. Export a simpler one."),
            > 0 => count,
            _ => throw GlbContainer.Refused(),
        };
    }

    /// <summary>The bytes of a buffer view.</summary>
    public ReadOnlyMemory<byte> View(int index)
    {
        var view = views[index];
        var offset = view.TryGetProperty("byteOffset", out var o) ? o.GetInt64() : 0;
        var length = view.GetProperty("byteLength").GetInt64();
        return view.GetProperty("buffer").GetInt32() == 0 && offset >= 0 && length > 0 && offset <= bin.Length - length
            ? bin.Slice((int)offset, (int)length)
            : throw GlbContainer.Refused();
    }

    /// <summary>A float attribute of <paramref name="width"/> numbers per point; short and byte ones are scaled to 0..1.</summary>
    public float[] Floats(int index, string type, int width)
    {
        var accessor = accessors[index];
        var component = accessor.GetProperty("componentType").GetInt32();
        var normalized = accessor.TryGetProperty("normalized", out var n) && n.GetBoolean();
        var size = component switch
        {
            Float => 4,
            UnsignedShort when normalized && width == 2 => 2,
            UnsignedByte when normalized && width == 2 => 1,
            _ => throw GlbContainer.Refused(),
        };
        var (bytes, stride, count) = Entries(accessor, index, type, size * width);
        var values = new float[count * width];
        for (var i = 0; i < values.Length; i++)
        {
            Check(i);
            var at = bytes.Span[((i / width * stride) + (i % width * size))..];
            var value = size switch
            {
                4 => BinaryPrimitives.ReadSingleLittleEndian(at),
                2 => BinaryPrimitives.ReadUInt16LittleEndian(at) / 65535f,
                _ => at[0] / 255f,
            };
            values[i] = float.IsFinite(value) ? value : throw GlbContainer.Refused("Some points in the model have no position. Export it again.");
        }

        return values;
    }

    /// <summary>The corners of the triangles, each below <paramref name="points"/>.</summary>
    public int[] Indices(int index, int points)
    {
        var accessor = accessors[index];
        var size = accessor.GetProperty("componentType").GetInt32() switch
        {
            UnsignedByte => 1,
            UnsignedShort => 2,
            UnsignedInt => 4,
            _ => throw GlbContainer.Refused(),
        };
        var (bytes, stride, count) = Entries(accessor, index, "SCALAR", size);
        var values = new int[count];
        for (var i = 0; i < count; i++)
        {
            Check(i);
            var at = bytes.Span[(i * stride)..];
            var value = size switch
            {
                4 => BinaryPrimitives.ReadUInt32LittleEndian(at),
                2 => BinaryPrimitives.ReadUInt16LittleEndian(at),
                _ => at[0],
            };
            values[i] = value < points ? (int)value : throw GlbContainer.Refused();
        }

        return values;
    }

    private void Check(int turn)
    {
        if (turn % GlbLimits.CheckEvery == 0)
        {
            ct.ThrowIfCancellationRequested();
        }
    }

    private (ReadOnlyMemory<byte> Bytes, int Stride, int Count) Entries(JsonElement accessor, int index, string type, int entry)
    {
        if (accessor.GetProperty("type").GetString() != type || accessor.TryGetProperty("sparse", out _))
        {
            throw GlbContainer.Refused();
        }

        var count = Count(index);
        var viewIndex = accessor.GetProperty("bufferView").GetInt32();
        var view = View(viewIndex);
        var stride = views[viewIndex].TryGetProperty("byteStride", out var s) ? s.GetInt32() : entry;
        var offset = accessor.TryGetProperty("byteOffset", out var o) ? o.GetInt64() : 0;
        return stride >= entry && stride <= 252 && offset >= 0 && offset + ((long)stride * (count - 1)) + entry <= view.Length
            ? (view[(int)offset..], stride, count)
            : throw GlbContainer.Refused();
    }
}
