// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>PUT /api/v1/walls/{wallId}/training</c>: the owner agrees.</summary>
/// <param name="TextVersion">The version of the text they were shown.</param>
public sealed record DeviceTrainingWallAgreement(int? TextVersion);
