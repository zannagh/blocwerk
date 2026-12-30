// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>Gyms the caller has to do with: the ones they help run, or climb in.</summary>
/// <param name="Gyms">The gyms, in the order of the route that answers them.</param>
public sealed record DeviceGymList(IEnumerable<DeviceGym> Gyms);
