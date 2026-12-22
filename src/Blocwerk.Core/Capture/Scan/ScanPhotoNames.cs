// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The names a scan's photos have outside the server: numbered in the manifest's order (<c>photos/p01.heic</c>), because the
/// name a photo was uploaded with can say more than the picture (<c>IMG_5230.HEIC</c>, or whatever a person called it). The
/// stored files and the stored manifest keep the uploaded names.
/// </summary>
internal static class ScanPhotoNames
{
    private static readonly JsonWriterOptions Written = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The numbered name of every photo among <paramref name="listed"/>, by its uploaded name.</summary>
    /// <param name="listed">The names the manifest lists, in its order.</param>
    /// <returns>Uploaded name to numbered name, exactly as listed; other files are not in it.</returns>
    public static IReadOnlyDictionary<string, string> Numbered(IEnumerable<string?> listed)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in listed.Where(n => ScanFileNames.KindOf(n) == ScanFileKind.Photo))
        {
            names.TryAdd(name!, $"photos/p{names.Count + 1:D2}{Path.GetExtension(name!).ToLowerInvariant()}");
        }

        return names;
    }

    /// <summary>
    /// The manifest with the numbered names: every text in it that is a photo's uploaded name, with or without the folder.
    /// Everything else stays as it is, fields the server does not know included.
    /// </summary>
    /// <param name="manifestJson">The stored manifest.</param>
    /// <param name="numbered">The names (<see cref="Numbered"/>).</param>
    /// <returns>The manifest a runner gets.</returns>
    public static string InManifest(string manifestJson, IReadOnlyDictionary<string, string> numbered)
    {
        // panelPhotos may name a photo in another case than files does; a name that differs only by case has its own number.
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (uploaded, name) in numbered)
        {
            names.TryAdd(uploaded, name);
            names.TryAdd(Path.GetFileName(uploaded), Path.GetFileName(name));
        }

        string? NameOf(string text) => numbered.GetValueOrDefault(text) ?? names.GetValueOrDefault(text);

        using var manifest = JsonDocument.Parse(manifestJson);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, Written))
        {
            Write(writer, manifest.RootElement, NameOf);
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value, Func<string, string?> nameOf)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    Write(writer, property.Value, nameOf);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    Write(writer, item, nameOf);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String when nameOf(value.GetString()!) is { } name:
                writer.WriteStringValue(name);
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
