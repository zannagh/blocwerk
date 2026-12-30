// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One page of the gyms, by name.</summary>
/// <param name="Gyms">The gyms of this page.</param>
/// <param name="NextPage">The number of the next page, or null on the last one.</param>
public sealed record DeviceGymListPage(IEnumerable<DeviceGym> Gyms, int? NextPage);
