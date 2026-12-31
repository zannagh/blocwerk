// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Which state of a wall's own version somebody read: its row and the change counter. The counter starts again after a
/// reset, so only the two together name a state.
/// </summary>
public readonly record struct WallProductVersion(Guid Id, long Version);
