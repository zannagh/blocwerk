// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Inventory;

/// <summary>What <see cref="WallHoldInventoryReader"/> reads of the wall itself, as the caller may see it.</summary>
/// <param name="Name">The wall's name.</param>
/// <param name="OwnerId">Its owner.</param>
/// <param name="UnderMaintenance">True in update mode.</param>
/// <param name="MaintenanceByUserId">Who turned update mode on.</param>
/// <param name="Role">The caller's role on the wall, if a member.</param>
internal sealed record WallHoldInventoryWall(string Name, Guid OwnerId, bool UnderMaintenance, Guid? MaintenanceByUserId, WallRole? Role);
