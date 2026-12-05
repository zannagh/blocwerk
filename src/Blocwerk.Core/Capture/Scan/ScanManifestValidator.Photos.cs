// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The photos taken with the scan: each listed, named once by <c>panelPhotos</c> (names compared without case), with a
/// whole panel or none, and no two on one panel (processing refuses that, so it is refused before the upload).
/// </summary>
public static partial class ScanManifestValidator
{
    private static void CheckPanelPhotos(
        IReadOnlyList<ScanPanelPhoto?>? photos, Dictionary<string, ScanFileEntry> files, ScanManifestErrors errors)
    {
        if (files.Keys.Count(n => ScanFileNames.KindOf(n) == ScanFileKind.Photo) > ScanPackageLimits.MaxPhotos
            || photos?.Count > ScanPackageLimits.MaxPhotos)
        {
            errors.Add($"A package may hold at most {ScanPackageLimits.MaxPhotos} photos.");
            return;
        }

        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var panels = new Dictionary<(int Col, int Row), string>();
        foreach (var photo in photos ?? [])
        {
            if (ScanFileNames.KindOf(photo?.File) != ScanFileKind.Photo)
            {
                errors.Add($"panelPhotos: \"{photo?.File}\" is not a photo file name (photos/*.heic|jpg|jpeg).");
                continue;
            }

            if (!named.Add(photo!.File!))
            {
                errors.Add($"panelPhotos names {photo.File} twice.");
                continue;
            }

            RequireListed(photo.File!, files, "panelPhotos", errors);
            CheckPanel(photo, panels, errors);
        }
    }

    private static void CheckPanel(ScanPanelPhoto photo, Dictionary<(int Col, int Row), string> panels, ScanManifestErrors errors)
    {
        if (photo.Col is null != photo.Row is null)
        {
            errors.Add($"panelPhotos: {photo.File} needs both col and row, or neither.");
        }
        else if (Math.Abs(photo.Col ?? 0) > ScanPackageLimits.MaxPanelOffset
            || Math.Abs(photo.Row ?? 0) > ScanPackageLimits.MaxPanelOffset)
        {
            errors.Add($"panelPhotos: {photo.File} lies more than {ScanPackageLimits.MaxPanelOffset} panels from the centre.");
        }
        else if (photo is { Col: { } col, Row: { } row } && !panels.TryAdd((col, row), photo.File!))
        {
            errors.Add($"panelPhotos: {photo.File} and {panels[(col, row)]} are both on panel ({col}, {row}); one photo per panel.");
        }
    }
}
