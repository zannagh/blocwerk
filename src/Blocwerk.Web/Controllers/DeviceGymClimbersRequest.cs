// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends to say whether climbers may add boulders to a gym's sections and mark any as gone.</summary>
/// <param name="Allowed">True lets them, false leaves both to the people who run the gym.</param>
public sealed record DeviceGymClimbersRequest(bool? Allowed);
