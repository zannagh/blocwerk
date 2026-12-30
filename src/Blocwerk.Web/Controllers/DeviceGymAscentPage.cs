// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One page of the caller's own logs by grade.</summary>
/// <param name="Ascents">The logs, the newest first.</param>
/// <param name="NextPage">The number of the next page, or null on the last one.</param>
public sealed record DeviceGymAscentPage(IEnumerable<DeviceGymAscent> Ascents, int? NextPage);
