// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of a confirm: the new version's number.</summary>
/// <param name="Version">From 1.</param>
public sealed record DeviceTrainingConfirmed(int Version);
