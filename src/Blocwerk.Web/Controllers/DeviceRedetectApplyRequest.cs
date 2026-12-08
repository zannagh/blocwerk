// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of a re-detect apply.</summary>
public sealed class DeviceRedetectApplyRequest
{
    /// <summary>
    /// The keys of the accepted proposals. Left out: every shape update, new hold, merge and removal of the plan; splits,
    /// stacks and offers for hand-made shapes are never applied unasked.
    /// </summary>
    public IReadOnlyList<string>? Accepted { get; set; }
}
