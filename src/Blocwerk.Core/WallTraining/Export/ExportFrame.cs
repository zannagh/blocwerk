// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>One photo as a download carries it: the painted image, its labels, and how many labels were dropped.</summary>
public sealed record ExportFrame(byte[] Image, int Width, int Height, IReadOnlyList<ExportLabel> Labels, int DroppedAtEdge, int Unchecked);
