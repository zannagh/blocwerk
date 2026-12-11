// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Bundles;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>A confirmed version of a training photo's labels, and what the administrator decided.</summary>
/// <param name="Id">The version.</param>
/// <param name="Version">Its number, from 1.</param>
/// <param name="ConfirmedAt">When it was confirmed.</param>
/// <param name="Approved">Approved for training.</param>
/// <param name="Rejected">Not used.</param>
/// <param name="Withdrawn">Taken back by the owner.</param>
public sealed record DeviceTrainingVersion(Guid Id, int Version, DateTimeOffset ConfirmedAt, bool Approved, bool Rejected, bool Withdrawn)
{
    /// <summary>The service's version.</summary>
    public static DeviceTrainingVersion From(TrainingBundleItem item) =>
        new(item.Id, item.Version, item.ConfirmedAt, item.Approved, item.Rejected, item.Withdrawn);
}
