// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>What a download held, and the mark to start the next one from.</summary>
public sealed record TrainingExportSummary(DateTimeOffset Until, int Bundles, int Withdrawn);
