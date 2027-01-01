// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>
/// Takes an uploaded model apart and writes a new file from it: geometry, one material and one picture encoded anew.
/// The upload itself is never stored, so no names, extras, outside addresses or unknown extensions get through.
/// </summary>
public static class GlbRewriter
{
    /// <summary>The model as it is stored.</summary>
    /// <param name="glb">The uploaded binary glTF.</param>
    /// <returns>The new file.</returns>
    /// <exception cref="HoldModelTooLargeException">The upload or the result is over the limit.</exception>
    /// <exception cref="HoldModelRefusedException">It is not a model the site takes.</exception>
    public static byte[] Rewrite(byte[] glb)
    {
        if (glb.Length > GlbLimits.MaxBytes)
        {
            throw new HoldModelTooLargeException();
        }

        try
        {
            var stored = Read(glb);
            return stored.Length <= GlbLimits.MaxBytes ? stored : throw new HoldModelTooLargeException();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or KeyNotFoundException
            or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            // A JSON value of another kind than expected, or an index to nothing.
            throw GlbContainer.Refused();
        }
    }

    private static byte[] Read(byte[] glb)
    {
        var (document, bin) = GlbContainer.Read(glb);
        using (document)
        {
            var root = document.RootElement;
            if (root.TryGetProperty("extensionsRequired", out var required) && required.GetArrayLength() > 0)
            {
                throw GlbContainer.Refused("The model needs something this site can't show. Export it without compression.");
            }

            var accessors = new GlbAccessors(root, bin);
            EnsureNothingElsewhere(root);
            var mesh = new GlbScene(root, accessors).Read();
            var picture = mesh.Image is { } image ? GlbTexture.Clean(root, accessors, image) : null;
            return GlbWriter.Write(mesh, picture);
        }
    }

    // Also of pictures nothing uses: a file that names an outside address is not taken at all.
    private static void EnsureNothingElsewhere(JsonElement root)
    {
        if (root.TryGetProperty("images", out var images) && images.EnumerateArray().Any(i => i.TryGetProperty("uri", out _)))
        {
            throw GlbContainer.Refused("The model has to be one file, with nothing kept elsewhere.");
        }
    }
}
