// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>How much of the owner's Wall Training quota is used.</summary>
/// <param name="Projects">Projects stored.</param>
/// <param name="MaxProjects">At most this many.</param>
/// <param name="Bytes">Bytes stored.</param>
/// <param name="MaxBytes">At most this many.</param>
public sealed record DeviceTrainingUsage(int Projects, int MaxProjects, long Bytes, long MaxBytes)
{
    /// <summary>The service's numbers.</summary>
    public static DeviceTrainingUsage From(TrainingUsage usage) => new(usage.Projects, usage.MaxProjects, usage.Bytes, usage.MaxBytes);
}
