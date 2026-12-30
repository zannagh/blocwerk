// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>A panel photo no training photo could be made from.</summary>
/// <param name="PanelId">The panel.</param>
/// <param name="Message">Why, for the owner.</param>
public sealed record DeviceTrainingWallRefusal(Guid PanelId, string Message);
