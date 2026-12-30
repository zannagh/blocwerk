// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Confirming a training photo's labels into frozen versions, editing again, and taking it all back.</summary>
public interface ITrainingBundleService
{
    /// <summary>What confirm would say now; null when the project is not the caller's or not a draft.</summary>
    Task<TrainingConfirmCheck?> CheckAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>The same, as if "whole image checked" were saved as <paramref name="wholeImageChecked"/>.</summary>
    Task<TrainingConfirmCheck?> CheckAsync(Guid projectId, bool wholeImageChecked, CancellationToken ct = default);

    /// <summary>
    /// Freezes the draft saved at <paramref name="stamp"/> into the next version; returns its number. Refused with the
    /// first blocking reason, or when the labels were saved since.
    /// </summary>
    Task<int> ConfirmAsync(Guid projectId, int stamp, CancellationToken ct = default);

    /// <summary>Opens a new draft on a confirmed project; the confirmed versions stay as they are.</summary>
    Task<bool> EditAgainAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>
    /// Takes the photo back for good: every version leaves later exports, and the photo and bundle files are removed
    /// at once. Only ids, hashes and dates stay. Works for a switched-off owner too.
    /// </summary>
    Task<bool> WithdrawAsync(Guid projectId, CancellationToken ct = default);

    Task<IReadOnlyList<TrainingBundleItem>> VersionsAsync(Guid projectId, CancellationToken ct = default);
}
