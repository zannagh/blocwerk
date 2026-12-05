// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>The download of approved training data, for instance administrators.</summary>
public interface ITrainingExportService
{
    /// <summary>Throws unless the caller is an instance administrator in their own browser session.</summary>
    Task EnsureAllowedAsync(CancellationToken ct = default);

    /// <summary>
    /// Writes the zip to <paramref name="output"/> as it is made: every photo whose newest approved version was approved
    /// (or withdrawn) since <paramref name="since"/>, as bundles, COCO and YOLO, the split list, credits and a report.
    /// </summary>
    Task<TrainingExportSummary> WriteAsync(Stream output, DateTimeOffset? since, CancellationToken ct = default);

    Task<IReadOnlyList<TrainingExportItem>> RecentAsync(CancellationToken ct = default);
}
