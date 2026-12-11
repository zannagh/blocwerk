// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Body of <c>POST …/projects/{id}/confirm</c>.</summary>
/// <param name="Stamp">The draft's stamp the owner checked; labels saved since refuse the confirm.</param>
public sealed record DeviceTrainingConfirm(int? Stamp);
