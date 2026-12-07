// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of the merge preview and the merge: two holds of the wall.</summary>
public sealed class DeviceHoldPairRequest
{
    /// <summary>The first hold; for the merge, the one that stays.</summary>
    public Guid? FirstId { get; set; }

    /// <summary>The second hold; for the merge, the one merged into the first.</summary>
    public Guid? SecondId { get; set; }
}
