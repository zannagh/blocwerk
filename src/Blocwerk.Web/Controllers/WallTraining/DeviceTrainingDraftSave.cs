// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>PUT …/projects/{id}/draft</c>: one editor save, against the stamp it was made on.</summary>
/// <param name="Stamp">The draft's stamp when the app read it.</param>
/// <param name="Added">New holds, with the app's own ids.</param>
/// <param name="Updated">Changed holds.</param>
/// <param name="Deleted">Deleted holds.</param>
public sealed record DeviceTrainingDraftSave(
    int? Stamp, IReadOnlyList<DeviceTrainingHold>? Added, IReadOnlyList<DeviceTrainingHold>? Updated, IReadOnlyList<Guid>? Deleted);
