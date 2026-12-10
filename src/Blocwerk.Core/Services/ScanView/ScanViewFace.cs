// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>One wall face as a panel photo shows it, and how well the mesh fits the photo there.</summary>
/// <param name="Id">The face's id in the geometry model.</param>
/// <param name="ErrorPx">Median distance between mesh and photo, photo pixels; null when it was not measured.</param>
/// <param name="Outline">The face's corners in the photo, pixels (at least 3 points of 2 numbers).</param>
public sealed record ScanViewFace(string Id, double? ErrorPx, double[][] Outline)
{
    /// <summary>The largest error at which the magnifier may turn into 3D.</summary>
    public const double MaxErrorPx = 5;

    /// <summary>Whether the magnifier may turn into 3D on this face; otherwise it stays a photo.</summary>
    public bool Lens => ErrorPx is >= 0 and <= MaxErrorPx;

    /// <summary>
    /// The direction the face's wall faces, in wall-model coordinates (3 numbers of length 1); null when the geometry
    /// model has none. The magnifier limits how far it turns by it.
    /// </summary>
    public double[]? Normal { get; init; }

    /// <summary>Whether the outline can be used.</summary>
    internal bool IsValid => Outline is { Length: >= 3 } && Outline.All(p => p is { Length: 2 });
}
