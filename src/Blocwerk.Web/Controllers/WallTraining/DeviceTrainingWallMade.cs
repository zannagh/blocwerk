// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>What one "make" did.</summary>
/// <param name="Made">The new projects: drafts, waiting for the detector and then for the owner.</param>
/// <param name="AlreadyThere">Projects these panel photos had before.</param>
/// <param name="Refused">Panel photos no training photo could be made from, and why.</param>
public sealed record DeviceTrainingWallMade(
    IReadOnlyList<Guid> Made, IReadOnlyList<Guid> AlreadyThere, IReadOnlyList<DeviceTrainingWallRefusal> Refused);
