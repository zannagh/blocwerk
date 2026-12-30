// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The gym somebody helps run since they accepted an invitation.</summary>
/// <param name="GymId">The gym.</param>
public sealed record DeviceGymJoined(Guid GymId);
