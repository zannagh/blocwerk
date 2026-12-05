// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.RegularExpressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>What <see cref="ChangeJournalPreflight"/> reads out of a package for one wall, from the entries' keys and images.</summary>
internal sealed partial class ChangeJournalPackageFacts
{
    private static readonly string[] PlacementColumns =
        [nameof(Hold.FacetId), nameof(Hold.PlaneAMm), nameof(Hold.PlaneBMm), nameof(Hold.FootprintMm), nameof(Hold.ProtrusionMm), nameof(Hold.VolumePlacementJson)];

    private ChangeJournalPackageFacts(ChangeJournalPackage package)
    {
        Referenced = package.Entries
            .SelectMany(e => new[] { e.KeyJson, e.BeforeJson, e.AfterJson })
            .OfType<string>()
            .SelectMany(text => GuidPattern().Matches(text).Select(m => Guid.Parse(m.Value)))
            .ToHashSet();
        BoulderHoldKeys = package.Entries.Where(e => e.EntityType == nameof(BoulderHold)).Select(e => e.KeyJson).ToHashSet();
        FirstBatchAt = package.Batches.Count == 0 ? null : package.Batches.Min(b => b.CreatedAt);
        PlacementWrites = package.Entries.Count(e => e.EntityType == nameof(Hold) && e.Op == ChangeJournalOp.Update && Writes(e.AfterJson, PlacementColumns));
        WallIds = package.Batches.Where(b => b.ScopeKind == ChangeJournalScopeKind.Wall && b.ScopeId is not null).Select(b => b.ScopeId!.Value)
            .Concat(package.BaseMarkers.Where(m => m.ScopeKind == ChangeJournalScopeKind.Wall && m.ScopeId is not null).Select(m => m.ScopeId!.Value))
            .Distinct()
            .ToList();
        Package = package;
    }

    /// <summary>Gets every id named anywhere in the package's entries.</summary>
    public HashSet<Guid> Referenced { get; }

    /// <summary>Gets the keys of the boulder-hold rows the package writes.</summary>
    public HashSet<string> BoulderHoldKeys { get; }

    /// <summary>Gets when the package's first batch was recorded on the source.</summary>
    public DateTimeOffset? FirstBatchAt { get; }

    /// <summary>Gets how many hold updates write the 3D placement columns.</summary>
    public int PlacementWrites { get; }

    /// <summary>Gets the walls the package is scoped to.</summary>
    public List<Guid> WallIds { get; }

    private ChangeJournalPackage Package { get; }

    public static ChangeJournalPackageFacts Read(ChangeJournalPackage package) => new(package);

    /// <summary>The wall's generation before and after the package, or null when the package does not change it.</summary>
    public (int Before, int After)? Generations(Guid wallId)
    {
        var images = WallEntries(wallId).ToList();
        var before = images.Select(e => Value(e.BeforeJson, nameof(Wall.CurrentGeneration))).FirstOrDefault(v => v is { ValueKind: JsonValueKind.Number });
        var after = images.Select(e => Value(e.AfterJson, nameof(Wall.CurrentGeneration))).LastOrDefault(v => v is { ValueKind: JsonValueKind.Number });
        return before is { } b && after is { } a ? (b.GetInt32(), a.GetInt32()) : null;
    }

    /// <summary>Whether the package's last word on the wall's look-over flag leaves it set; null when it never writes it.</summary>
    public bool? LeavesLookOverPending(Guid wallId)
    {
        var last = WallEntries(wallId).Select(e => Value(e.AfterJson, nameof(Wall.LookOverPendingSince))).LastOrDefault(v => v is not null);
        return last is { } value ? value.ValueKind != JsonValueKind.Null : null;
    }

    /// <summary>The grid positions the package gives the wall a new panel at, with that panel's generation.</summary>
    public List<(int Col, int Row, int Generation)> NewPanels(Guid wallId) =>
        Package.Entries
            .Where(e => e.EntityType == nameof(WallPanel) && e.Op == ChangeJournalOp.Insert)
            .Select(e => (Wall: Value(e.AfterJson, nameof(WallPanel.WallId)), Col: Value(e.AfterJson, nameof(WallPanel.Col)), Row: Value(e.AfterJson, nameof(WallPanel.Row)), Gen: Value(e.AfterJson, nameof(WallPanel.Generation))))
            .Where(p => p.Wall is { ValueKind: JsonValueKind.String } w && w.GetGuid() == wallId && p.Col is not null && p.Row is not null && p.Gen is not null)
            .Select(p => (p.Col!.Value.GetInt32(), p.Row!.Value.GetInt32(), p.Gen!.Value.GetInt32()))
            .Distinct()
            .ToList();

    /// <summary>The value the package's first image of the wall had for <paramref name="column"/> before it wrote it, when it writes it.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="column">The column.</param>
    /// <returns>Whether the package writes it, and the value before (null when it was null).</returns>
    public (bool Writes, string? Before) WallColumnBefore(Guid wallId, string column)
    {
        var first = WallEntries(wallId).Select(e => Value(e.BeforeJson, column)).FirstOrDefault(v => v is not null);
        return first is { } value ? (true, value.ValueKind == JsonValueKind.String ? value.GetString() : null) : (false, null);
    }

    private static bool Writes(string? json, string[] columns) =>
        json is not null && columns.Any(c => Value(json, c) is not null);

    private static JsonElement? Value(string? json, string property)
    {
        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(property, out var value) ? value.Clone() : null;
    }

    private IEnumerable<ChangeJournalPackageEntry> WallEntries(Guid wallId) =>
        Package.Entries.Where(e => e.EntityType == nameof(Wall) && GuidPattern().Match(e.KeyJson).Value == wallId.ToString());

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidPattern();
}
