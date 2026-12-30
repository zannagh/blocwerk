// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of <c>DELETE /api/v1/walls/{wallId}/training</c>.</summary>
/// <param name="PhotosTakenBack">How many training photos this call took back; 0 when it was off already.</param>
public sealed record DeviceTrainingWallOff(int PhotosTakenBack);
