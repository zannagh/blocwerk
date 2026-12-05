// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>The file lists, the package size, the mesh, and the cross-check that every file is used and every used file listed.</summary>
public static partial class ScanManifestValidator
{
    private static Dictionary<string, ScanFileEntry> CheckFiles(IReadOnlyList<ScanFileEntry>? files, ScanManifestErrors errors)
    {
        var valid = new Dictionary<string, ScanFileEntry>(StringComparer.Ordinal);
        if (files is not { Count: > 0 } || files.Count > ScanPackageLimits.MaxFiles)
        {
            errors.Add($"files must list between 1 and {ScanPackageLimits.MaxFiles} files.");
            return valid;
        }

        foreach (var file in files)
        {
            if (!CheckFile(file, errors))
            {
                continue;
            }

            if (ScanFileNames.KindOf(file!.Name) == ScanFileKind.Raw)
            {
                errors.Add($"files lists {file.Name}; raw streams belong in rawFiles.");
            }
            else if (!valid.TryAdd(file!.Name!, file))
            {
                errors.Add($"files lists {file.Name} twice.");
            }
        }

        return valid;
    }

    /// <summary>Optional; when sent, only <c>raw/</c> files, each once.</summary>
    private static void CheckRawFiles(IReadOnlyList<ScanFileEntry>? files, ScanManifestErrors errors)
    {
        if (files is null)
        {
            return;
        }

        if (files.Count > ScanPackageLimits.MaxRawFiles)
        {
            errors.Add($"rawFiles may list at most {ScanPackageLimits.MaxRawFiles} files.");
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (ScanFileNames.KindOf(file?.Name) != ScanFileKind.Raw)
            {
                errors.Add($"rawFiles: \"{file?.Name}\" is not a raw/* file name.");
            }
            else if (CheckFile(file, errors) && !names.Add(file!.Name!))
            {
                errors.Add($"rawFiles lists {file.Name} twice.");
            }
        }
    }

    private static void CheckPackageSize(ScanManifest m, long maxBytes, ScanManifestErrors errors)
    {
        var entries = (m.Files ?? []).Concat(m.RawFiles ?? []).Take(ScanPackageLimits.MaxFiles + ScanPackageLimits.MaxRawFiles);

        // Each entry is capped by its kind before it is added, so the sum cannot overflow.
        var total = entries.Sum(f => Math.Clamp(f?.Bytes ?? 0, 0, ScanPackageLimits.MaxVideoFileBytes));
        if (total > maxBytes)
        {
            errors.Add($"The package is {total / (1024 * 1024)} MB; at most {maxBytes / (1024 * 1024)} MB are taken.");
        }
    }

    private static bool CheckFile(ScanFileEntry? file, ScanManifestErrors errors)
    {
        if (file is null || ScanFileNames.KindOf(file.Name) == ScanFileKind.Invalid)
        {
            errors.Add($"\"{file?.Name}\" is not a package file name (video/*.mov|mp4, depth/*.png, confidence/*.png, mesh/*.ply, raw/*, photos/*.heic|jpg|jpeg).");
            return false;
        }

        var cap = ScanPackageLimits.MaxBytesOf(file.Name!);
        if (file.Bytes is not { } bytes || bytes <= 0 || bytes > cap)
        {
            errors.Add($"{file.Name}: bytes must be between 1 and {cap} (got {file.Bytes}).");
            return false;
        }

        if (file.Sha256 is null || !Sha256Hex().IsMatch(file.Sha256))
        {
            errors.Add($"{file.Name}: sha256 must be 64 lowercase hex digits.");
            return false;
        }

        return true;
    }

    /// <summary>Required, unless the manifest says an interrupted recording lost it; a mesh that is sent is always checked.</summary>
    private static void CheckMesh(
        ScanMesh? mesh, ScanRecovery? recovery, Dictionary<string, ScanFileEntry> files, ScanManifestErrors errors)
    {
        if (mesh is null && recovery?.MeshMissing == true)
        {
            return;
        }

        if (ScanFileNames.KindOf(mesh?.File) != ScanFileKind.Mesh)
        {
            errors.Add("mesh.file must name the ARKit mesh (mesh/*.ply).");
            return;
        }

        RequireListed(mesh!.File!, files, "mesh.file", errors);
    }

    private static void CheckUnreferenced(ScanManifest m, Dictionary<string, ScanFileEntry> files, ScanManifestErrors errors)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in (m.Segments ?? []).SelectMany(s => s.Videos ?? []))
        {
            AddIf(used, piece.File);
        }

        foreach (var depth in m.Depth ?? [])
        {
            AddIf(used, depth.File);
            AddIf(used, depth.ConfidenceFile);
        }

        AddIf(used, m.Mesh?.File);
        foreach (var photo in m.PanelPhotos ?? [])
        {
            AddIf(used, photo?.File);
        }

        foreach (var name in files.Keys.Where(n => !used.Contains(n)))
        {
            errors.Add($"files lists {name}, but nothing in the manifest uses it.");
        }
    }

    private static void RequireListed(string name, Dictionary<string, ScanFileEntry> files, string field, ScanManifestErrors errors)
    {
        if (!files.ContainsKey(name))
        {
            errors.Add($"{field} names {name}, which files does not list.");
        }
    }

    private static void AddIf(HashSet<string> set, string? name)
    {
        if (name is not null)
        {
            set.Add(name);
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Hex();
}
