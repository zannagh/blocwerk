// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>One project as its owner sees it.</summary>
/// <param name="Project">The row (not tracked).</param>
/// <param name="Similar">The owner's other projects with a similar photo.</param>
/// <param name="Blurry">The photo measured as blurred.</param>
public sealed record TrainingProjectDetail(TrainingProject Project, IReadOnlyList<TrainingProjectItem> Similar, bool Blurry);
