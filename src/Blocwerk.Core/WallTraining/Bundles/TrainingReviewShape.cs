// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>One hold's outline as an SVG path (holes included), and whether a person vouched for it.</summary>
public sealed record TrainingReviewShape(string Path, bool Checked);
