// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Small hand-made labels and outlines for the Wall Training tests.</summary>
internal static class TrainingLabelSamples
{
    /// <summary>A square contour around (x, y).</summary>
    public static HoldOutlineResult Outline(double x, double y)
    {
        var shape = Square(0.03);
        var polygon = shape.Select(p => new NormalizedPoint(x + p.Dx, y + p.Dy)).ToList();
        return new HoldOutlineResult(
            polygon, x, y, shape, 100, new HoldOutlineBounds(x - 0.03, y - 0.03, 0.06, 0.06), 0.9, HoldOutlineMethod.Contour, new HoldFingerprint());
    }

    /// <summary>A round contour of <paramref name="points"/> points around (x, y).</summary>
    public static HoldOutlineResult RoundOutline(double x, double y, double radius, int points)
    {
        List<ShapePoint> shape = [.. Enumerable.Range(0, points).Select(i => new ShapePoint
        {
            Dx = radius * Math.Cos(2 * Math.PI * i / points),
            Dy = radius * Math.Sin(2 * Math.PI * i / points),
        })];
        var polygon = shape.Select(p => new NormalizedPoint(x + p.Dx, y + p.Dy)).ToList();
        return new HoldOutlineResult(
            polygon, x, y, shape, 1000, new HoldOutlineBounds(x - radius, y - radius, 2 * radius, 2 * radius), 0.9, HoldOutlineMethod.Contour, new HoldFingerprint());
    }

    public static List<ShapePoint> Square(double half) =>
        [new() { Dx = -half, Dy = -half }, new() { Dx = half, Dy = -half }, new() { Dx = half, Dy = half }, new() { Dx = -half, Dy = half }];

    /// <summary>A hold as the editor hands it back.</summary>
    public static Hold Hold(double x, double y, Guid? id = null, string? color = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        X = x,
        Y = y,
        Radius = 0.03,
        ShapePoints = Square(0.03),
        Color = color,
    };
}
