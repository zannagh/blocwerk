// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>A panel photo's camera: <c>x_cam = r·X + t</c> in wall-model mm (x right, y down, z forward).</summary>
/// <param name="F">Focal length, photo pixels.</param>
/// <param name="Cx">Principal point x, photo pixels.</param>
/// <param name="Cy">Principal point y, photo pixels.</param>
/// <param name="K1">Radial distortion, r² term.</param>
/// <param name="K2">Radial distortion, r⁴ term.</param>
/// <param name="R">Rotation, row by row (9 numbers).</param>
/// <param name="T">Translation, mm (3 numbers).</param>
/// <param name="Faces">The wall faces in the photo. The magnifier turns into 3D only on those that allow it.</param>
public sealed record ScanViewCamera(
    double F,
    double Cx,
    double Cy,
    double K1,
    double K2,
    double[] R,
    double[] T,
    IReadOnlyList<ScanViewFace>? Faces = null);
