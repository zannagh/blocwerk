// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.WallTraining;

/// <summary>The detector that made a proposal and how it was set, so a trainer knows what the labels corrected.</summary>
public sealed record TrainingModelInfo
{
    private static readonly ConcurrentDictionary<string, string> Hashes = new();

    public string Name { get; init; } = string.Empty;

    /// <summary>SHA-256 of the model file, hex; null when the app could not read it (e.g. detection ran elsewhere).</summary>
    public string? Sha256 { get; init; }

    public bool Tiling { get; init; }

    public int TileSize { get; init; }

    public int TileOverlap { get; init; }

    public double Threshold { get; init; }

    public string DetectorVersion { get; init; } = string.Empty;

    public string AppVersion { get; init; } = string.Empty;

    public static TrainingModelInfo From(HoldDetectionSettings settings) => new()
    {
        Name = Path.GetFileName(settings.ModelPath),
        Sha256 = FileHash(settings.ModelPath),
        Tiling = settings.Tiling.Enabled,
        TileSize = settings.Tiling.TileSize,
        TileOverlap = settings.Tiling.Overlap,
        Threshold = settings.Tiling.Confidence,
        DetectorVersion = VersionOf(typeof(IHoldDetectionService).Assembly),
        AppVersion = VersionOf(typeof(TrainingModelInfo).Assembly),
    };

    private static string? FileHash(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            // The model is large and rarely changes: hash it once per file version.
            var key = $"{Path.GetFullPath(path)}|{File.GetLastWriteTimeUtc(path).Ticks}";
            return Hashes.GetOrAdd(key, _ =>
            {
                using var file = File.OpenRead(path);
                return Convert.ToHexStringLower(SHA256.HashData(file));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string VersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString()
        ?? string.Empty;
}
