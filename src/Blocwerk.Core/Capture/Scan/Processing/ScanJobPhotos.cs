// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Which photos of a scan go into its job, with their panels, checked against the package.</summary>
public static class ScanJobPhotos
{
    /// <summary>The largest panel column or row accepted (as in the manifest).</summary>
    public const int MaxPanelOffset = 100;

    /// <summary>
    /// The package's photos with the panel the manifest gives them (null when it gives none), in package order, for the
    /// start dialog.
    /// </summary>
    public static IReadOnlyList<ScanPanelPhoto> Offered(ScanManifest manifest)
    {
        var panels = (manifest.PanelPhotos ?? []).Where(p => p.File is not null)
            .GroupBy(p => p.File!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return (manifest.Files ?? []).Where(f => ScanFileNames.KindOf(f.Name) == ScanFileKind.Photo)
            .Select(f => panels.TryGetValue(f.Name!, out var p) ? p with { File = f.Name } : new ScanPanelPhoto(f.Name, null, null))
            .ToList();
    }

    /// <summary>
    /// The photos to process: <paramref name="requested"/> (each a photo of the package, with a panel), or when that is
    /// null the manifest's photos that have a panel. Throws <see cref="ScanUploadException"/> (400) when one is not usable,
    /// and when none is left. The job names them by number (<see cref="ScanPhotoNames"/>).
    /// </summary>
    public static IReadOnlyList<ScanJobPhoto> Choose(ScanManifest manifest, IReadOnlyList<ScanPanelPhoto>? requested)
    {
        var offered = Offered(manifest);
        var chosen = requested ?? offered.Where(p => p.Col is not null && p.Row is not null).ToList();
        var names = ScanPhotoNames.Numbered(offered.Select(o => o.File));
        var result = new List<ScanJobPhoto>();
        foreach (var photo in chosen)
        {
            var file = (offered.FirstOrDefault(o => o.File == photo.File)
                        ?? offered.FirstOrDefault(o => string.Equals(o.File, photo.File, StringComparison.OrdinalIgnoreCase)))?.File
                       ?? throw Bad($"{photo.File} is not a photo of this scan.");
            if (photo.Col is not { } col || photo.Row is not { } row || Math.Abs(col) > MaxPanelOffset || Math.Abs(row) > MaxPanelOffset)
            {
                throw Bad($"Give {file} a panel (column and row within ±{MaxPanelOffset}).");
            }

            result.Add(new ScanJobPhoto(names[file], Path.GetFileNameWithoutExtension(names[file]), col, row, file));
        }

        if (result.Count == 0)
        {
            throw Bad("Choose at least one photo and its panel.");
        }

        if (result.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        {
            throw Bad("A photo is chosen twice; choose it once.");
        }

        if (result.GroupBy(p => (p.Col, p.Row)).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw Bad($"Two photos are set to the same panel ({twice.Key.Col}, {twice.Key.Row}).");
        }

        return result;
    }

    private static ScanUploadException Bad(string message) => new(ScanUploadException.BadRequest, message);
}
