// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Point cloud files as the pipeline's cloud stage writes them (Open3D: doubles, normals, colours), and broken ones.</summary>
internal static class PlyFile
{
    /// <summary>A binary little-endian cloud of <paramref name="points"/> points with normals and colours.</summary>
    /// <param name="points">How many points are written.</param>
    /// <param name="format">The header's format.</param>
    /// <param name="normals">Whether normals are written.</param>
    /// <param name="extra">Header lines after the vertex properties.</param>
    /// <param name="claimed">The vertex count the header claims, when it lies.</param>
    /// <param name="xType">The type the header gives x (the bytes stay doubles).</param>
    public static byte[] Cloud(
        int points, string format = "binary_little_endian", bool normals = true, string extra = "", string? claimed = null, string xType = "double")
    {
        var header = new StringBuilder($"ply\nformat {format} 1.0\ncomment Created by Open3D\nelement vertex {claimed ?? points.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n");
        header.Append($"property {xType} x\nproperty double y\nproperty double z\n");
        if (normals)
        {
            header.Append("property double nx\nproperty double ny\nproperty double nz\n");
        }

        header.Append("property uchar red\nproperty uchar green\nproperty uchar blue\n").Append(extra).Append("end_header\n");
        using var stream = new MemoryStream();
        stream.Write(Encoding.ASCII.GetBytes(header.ToString()));
        using var writer = new BinaryWriter(stream);
        for (var i = 0; i < points; i++)
        {
            foreach (var value in normals ? new double[] { i * 0.0025, 0.1, 0, 0, 0, -1 } : [i * 0.0025, 0.1, 0])
            {
                writer.Write(value);
            }

            writer.Write([(byte)200, (byte)120, (byte)60]);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
