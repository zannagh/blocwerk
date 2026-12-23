// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// The header of the scan's cleaned point cloud (binary little-endian PLY with one vertex element): read and checked
/// without reading the points, and the file's length checked against it, so a cut-off or foreign file is refused.
/// </summary>
public static class ScanPlyHeader
{
    private const int MaxHeaderBytes = 8192;

    private static readonly string[] Required = ["x", "y", "z", "nx", "ny", "nz"];

    private static readonly string[] Real = ["float", "float32", "double", "float64"];

    private static readonly Dictionary<string, int> Sizes = new(StringComparer.Ordinal)
    {
        ["char"] = 1, ["uchar"] = 1, ["int8"] = 1, ["uint8"] = 1, ["short"] = 2, ["ushort"] = 2, ["int16"] = 2, ["uint16"] = 2,
        ["int"] = 4, ["uint"] = 4, ["int32"] = 4, ["uint32"] = 4, ["float"] = 4, ["float32"] = 4, ["double"] = 8, ["float64"] = 8,
    };

    /// <summary>Checks the file and returns its number of points.</summary>
    /// <param name="path">The PLY file.</param>
    /// <returns>How many points it holds.</returns>
    /// <exception cref="UserFacingException">It is not such a file, or not whole.</exception>
    public static long Check(string path)
    {
        using var stream = File.OpenRead(path);
        return Check(stream);
    }

    /// <summary>Checks an opened file (from its start) and returns its number of points.</summary>
    /// <param name="stream">The file, read from where it is; its length is the file's.</param>
    /// <returns>How many points it holds.</returns>
    /// <exception cref="UserFacingException">It is not such a file, or not whole.</exception>
    public static long Check(Stream stream)
    {
        var (lines, headerBytes) = ReadHeader(stream);
        Require(lines.Count > 2 && lines[0] == "ply" && lines[1] == "format binary_little_endian 1.0", "it is not a binary little-endian PLY file");
        long? points = null;
        var row = 0;
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var words in lines.Skip(2).Where(l => !l.StartsWith("comment", StringComparison.Ordinal)).Select(l => l.Split(' ')))
        {
            if (words is ["element", "vertex", var count] && points is null)
            {
                Require(long.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0, "it has no points");
                points = n;
            }
            else if (words is ["property", var type, var name] && points is not null && Sizes.TryGetValue(type, out var size))
            {
                row += size;
                Require(types.TryAdd(name, type), $"its property {name} is named twice");
            }
            else
            {
                Require(false, $"its header line \"{string.Join(' ', words)}\" is not one of a point cloud");
            }
        }

        Require(points is not null && Required.All(types.ContainsKey), "it lacks positions or normals");
        Require(Required.All(name => Real.Contains(types[name])), "its positions or normals are not float or double");
        Require(Fits(stream.Length, headerBytes, points!.Value, row), "its length does not match its header");
        return points.Value;
    }

    /// <summary>Whether the file is exactly the header plus the points; a count so large the product overflows is not.</summary>
    private static bool Fits(long length, long headerBytes, long points, int row)
    {
        try
        {
            return length == checked(headerBytes + (points * row));
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static (List<string> Lines, long Bytes) ReadHeader(Stream stream)
    {
        var bytes = new List<byte>();
        var lines = new List<string>();
        int b;
        while ((b = stream.ReadByte()) >= 0)
        {
            Require(stream.Position <= MaxHeaderBytes, "its header is too long");
            if (b != '\n')
            {
                bytes.Add((byte)b);
                continue;
            }

            var line = Encoding.ASCII.GetString([.. bytes]).TrimEnd('\r');
            bytes.Clear();
            if (line == "end_header")
            {
                return (lines, stream.Position);
            }

            lines.Add(line);
        }

        Require(false, "its header has no end");
        return (lines, 0);
    }

    private static void Require(bool ok, string problem)
    {
        if (!ok)
        {
            throw new UserFacingException($"The scan's point cloud cannot be used: {problem}.");
        }
    }
}
