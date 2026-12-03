// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Wall Training's private files, under <c>training/</c> of the wall-image storage root: apart from the capture store,
/// whose sweeps know nothing of them. No asset route serves this folder.
/// </summary>
public sealed class TrainingFileStore(ICaptureFileStore files)
{
    public const string Folder = "training";

    public ICaptureFileStore Files => files;

    public static TrainingFileStore For(BlocwerkSettings settings) =>
        new(FileSystemCaptureFileStore.At(Path.Combine(settings.WallImage.StoragePath, Folder)));

    /// <summary>Removes files after their rows are gone; one that cannot be removed is reported, not thrown.</summary>
    public IReadOnlyList<string> TryDelete(IEnumerable<string?> names)
    {
        var left = new List<string>();
        foreach (var name in names.Where(n => !string.IsNullOrEmpty(n)))
        {
            try
            {
                files.Delete(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                left.Add(name!);
            }
        }

        return left;
    }
}
