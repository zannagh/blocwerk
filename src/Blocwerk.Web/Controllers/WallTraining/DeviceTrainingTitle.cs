// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>PATCH /api/v1/me/wall-training/projects/{id}</c>: the new name.</summary>
/// <param name="Title">At most 200 characters.</param>
public sealed record DeviceTrainingTitle(string? Title);
