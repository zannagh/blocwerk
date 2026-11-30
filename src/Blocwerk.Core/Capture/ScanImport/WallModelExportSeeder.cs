// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL, development only. Gives a local wall the geometry version of an exported wall model folder
/// (<c>model.json</c>, <c>textures.json</c>, <c>splat.json</c>: the rows as JSON; <c>files/</c>: the stored files),
/// so a local instance can show a real wall's 3D view and textures without a database copy.
/// </summary>
public sealed class WallModelExportSeeder(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICaptureFileStore files)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Adds the folder's model to <paramref name="wallId"/> as its active version; returns the new model id.</summary>
    public async Task<Guid> SeedAsync(Guid wallId, string folder, CancellationToken ct)
    {
        var model = Read<WallGeometryModel>(folder, "model.json");
        var textures = Read<List<WallGeometryTexture>>(folder, "textures.json");
        var splats = File.Exists(Path.Combine(folder, "splat.json")) ? Read<List<WallGeometrySplat>>(folder, "splat.json") : [];
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        foreach (var active in await db.WallGeometryModels.Where(m => m.WallId == wallId && m.IsActive).ToListAsync(ct))
        {
            active.IsActive = false;
        }

        await db.SaveChangesAsync(ct);   // the unique active-model index: the old one goes first
        var modelId = Guid.NewGuid();
        model.Id = modelId;
        model.WallId = wallId;
        model.IsActive = true;
        model.CreatedByUserId = null;
        model.DerivedFromModelId = null;
        db.WallGeometryModels.Add(model);
        foreach (var t in textures)
        {
            t.Id = Guid.NewGuid();
            t.GeometryModelId = modelId;
            CopyFiles(folder, t.StoredPath, t.MaskStoredPath, t.SourceMapStoredPath);
            db.WallGeometryTextures.Add(t);
        }

        foreach (var s in splats)
        {
            s.Id = Guid.NewGuid();
            s.GeometryModelId = modelId;
            CopyFiles(folder, s.StoredPath, s.MobileStoredPath, s.UncleanedStoredPath);
            CopyFiles(folder, [.. SplatLodLadder.Parse(s.LodLevelsJson).Select(l => l.StoredPath)]);
            db.WallGeometrySplats.Add(s);
        }

        await db.SaveChangesAsync(ct);
        return modelId;
    }

    private static T Read<T>(string folder, string name)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, name)));
        foreach (var row in node is JsonArray array ? array.OfType<JsonObject>() : node is JsonObject one ? [one] : [])
        {
            HexToBase64(row);
        }

        return node.Deserialize<T>(Json) ?? throw new InvalidOperationException($"{name} is empty.");
    }

    /// <summary>Postgres <c>row_to_json</c> writes bytea as <c>\x…</c> hex; the serializer wants base64.</summary>
    private static void HexToBase64(JsonObject row)
    {
        foreach (var (key, value) in row.ToList())
        {
            if (value is JsonValue v && v.TryGetValue<string>(out var s) && s.StartsWith("\\x", StringComparison.Ordinal))
            {
                row[key] = Convert.ToBase64String(Convert.FromHexString(s[2..]));
            }
        }
    }

    private void CopyFiles(string folder, params string?[] names)
    {
        foreach (var name in names.OfType<string>())
        {
            var source = Path.Combine(folder, "files", Path.GetFileName(name));
            var target = files.ResolvePhysicalPath(name);
            if (File.Exists(source) && target is not null && !File.Exists(target))
            {
                File.Copy(source, target);
            }
        }
    }
}
