// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>A past download as the administration page lists it.</summary>
public sealed record TrainingExportItem(DateTimeOffset At, DateTimeOffset? Since, DateTimeOffset Until, int Bundles, int Withdrawn);
