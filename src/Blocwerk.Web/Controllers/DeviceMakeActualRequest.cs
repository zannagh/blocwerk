// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The optional body of making a virtual hold actual.</summary>
public sealed class DeviceMakeActualRequest
{
    /// <summary>The detected hold whose place and look the virtual one takes over; without it the virtual hold stays as it is.</summary>
    public Guid? DetectedHoldId { get; set; }
}
