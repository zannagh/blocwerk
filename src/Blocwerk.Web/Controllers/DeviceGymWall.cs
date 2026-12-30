// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A gym's wall as the companion app lists it.</summary>
/// <param name="Id">The wall.</param>
/// <param name="Name">Its name.</param>
/// <param name="PhotoSha256">The hash of its cover photo, or null without one.</param>
public sealed record DeviceGymWall(Guid Id, string Name, string? PhotoSha256);
