// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>Answer of a saved draft or areas: the stamp to send with the next save.</summary>
/// <param name="Stamp">The new stamp.</param>
public sealed record DeviceTrainingSaved(int Stamp);
