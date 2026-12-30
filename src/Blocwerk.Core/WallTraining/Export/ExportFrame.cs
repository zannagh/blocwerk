// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>One photo as a download carries it: the painted image, its labels, and how many labels were dropped.</summary>
public sealed record ExportFrame(byte[] Image, int Width, int Height, IReadOnlyList<ExportLabel> Labels, int DroppedAtEdge, int Unchecked)
{
    /// <summary>What the detector had proposed on the pixels that are not grey, whatever became of it.</summary>
    public IReadOnlyList<ExportLabel> Proposed { get; init; } = [];

    /// <summary>What the photo may be trained for (<see cref="TrainingPurposes"/>).</summary>
    public IReadOnlyList<string> TrainFor { get; init; } = TrainingPurposes.HoldsAlone;
}
