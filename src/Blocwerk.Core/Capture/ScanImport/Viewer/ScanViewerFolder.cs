// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>
/// The pipeline's <c>viewer/</c> folder, read and checked as a whole: <see cref="Load"/> throws on anything missing or
/// wrong, so an import never stores half of it.
/// </summary>
/// <param name="Root">The <c>viewer</c> folder.</param>
/// <param name="Manifest">Its checked <c>viewer.json</c>.</param>
public sealed record ScanViewerFolder(string Root, ScanViewerManifest Manifest)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The viewer folder of a pipeline output; null when the pipeline wrote none (or has not finished it).</summary>
    /// <param name="pipelineFolder">The pipeline's output folder, which holds <c>viewer/</c>.</param>
    /// <returns>The checked folder, or null.</returns>
    /// <exception cref="InvalidOperationException">Something in it is missing or wrong.</exception>
    public static ScanViewerFolder? Load(string pipelineFolder) => LoadViewer(Path.Combine(pipelineFolder, "viewer"));

    /// <summary>A <c>viewer</c> folder itself; null when it has no <c>viewer.json</c>.</summary>
    /// <param name="viewerFolder">The folder that holds <c>viewer.json</c>.</param>
    /// <returns>The checked folder, or null.</returns>
    /// <exception cref="InvalidOperationException">Something in it is missing or wrong.</exception>
    public static ScanViewerFolder? LoadViewer(string viewerFolder)
    {
        var root = Path.GetFullPath(viewerFolder);
        var path = Path.Combine(root, "viewer.json");
        if (!File.Exists(path))
        {
            return null;
        }

        var folder = new ScanViewerFolder(root, Parse(path));
        ScanViewerChecks.Check(folder);
        return folder;
    }

    /// <summary>The full path of a file named by the manifest.</summary>
    /// <param name="relative">The path relative to <see cref="Root"/>.</param>
    /// <returns>The full path.</returns>
    /// <exception cref="InvalidOperationException">It is missing or outside the folder.</exception>
    public string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(Root, relative));
        Require(full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal), $"{relative} is outside the folder");
        Require(File.Exists(full), $"{relative} is missing");
        Require(!HasLink(full), $"{relative} is a link");
        return full;
    }

    /// <summary>A photo's tiles: level, column, row and path under the folder.</summary>
    /// <param name="photo">The photo.</param>
    /// <returns>Its tiles.</returns>
    public static IEnumerable<(int Level, int Col, int Row, string Path)> Tiles(ScanViewerPhoto photo) =>
        photo.Levels.SelectMany(level => level.Value.Select(name =>
        {
            var cell = name.Split('_');
            Require(cell.Length == 2, $"{name} is not a tile name");
            return (Number(level.Key), Number(cell[0]), Number(cell[1]), $"tiles/{photo.Name}/x{level.Key}/{name}.webp");
        }));

    /// <summary>Throws the folder's refusal unless <paramref name="ok"/>.</summary>
    /// <param name="ok">The condition.</param>
    /// <param name="problem">What is wrong, for the message.</param>
    internal static void Require(bool ok, string problem)
    {
        if (!ok)
        {
            throw new InvalidOperationException($"The scan's viewer folder is not usable: {problem}.");
        }
    }

    /// <summary>Whether the file, or a folder between it and <see cref="Root"/>, is a symbolic link (it could point anywhere).</summary>
    private bool HasLink(string full)
    {
        for (FileSystemInfo? at = new FileInfo(full); at is not null && at.FullName != Root; at = Parent(at))
        {
            if (at.LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static DirectoryInfo? Parent(FileSystemInfo info) => info is FileInfo file ? file.Directory : ((DirectoryInfo)info).Parent;

    /// <summary>A whole number written the one plain way (no sign, no leading zero, no spaces).</summary>
    private static int Number(string text)
    {
        Require(
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                && value.ToString(CultureInfo.InvariantCulture) == text,
            $"{text} is not a plain number");
        return value;
    }

    private static ScanViewerManifest Parse(string path)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<ScanViewerManifest>(File.ReadAllText(path), Json);
            Require(manifest is { Version: 1, Photos: not null }, "viewer.json is not version 1");
            return manifest!;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The scan's viewer folder is not usable: viewer.json cannot be read.", ex);
        }
    }
}
