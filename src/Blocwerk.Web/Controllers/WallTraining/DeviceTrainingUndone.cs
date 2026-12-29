// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Undoing a training merge or split.</summary>
/// <param name="Reverted">Whether it was undone.</param>
/// <param name="Error">Why not.</param>
/// <param name="Stamp">The draft's stamp now, when undone.</param>
public sealed record DeviceTrainingUndone(bool Reverted, string? Error, int? Stamp);
