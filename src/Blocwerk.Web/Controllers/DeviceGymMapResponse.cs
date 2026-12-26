// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Controllers;

/// <summary>A gym's published map and what stands on it; <see cref="Map"/> null when none is published, and then no boulders.</summary>
public sealed record DeviceGymMapResponse(GymMapDocument? Map, IReadOnlyList<DeviceGymMapBoulder> Boulders);
