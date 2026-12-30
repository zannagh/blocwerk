// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends to bar whoever left something in a gym's sections.</summary>
/// <param name="Kind">Comment, BetaVideo, Boulder or DisputeMessage.</param>
/// <param name="TargetId">The comment, clip, boulder or message.</param>
public sealed record DeviceGymBarRequest(string? Kind, Guid? TargetId);
