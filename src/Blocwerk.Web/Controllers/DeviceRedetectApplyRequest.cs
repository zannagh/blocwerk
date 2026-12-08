// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of a re-detect apply.</summary>
public sealed class DeviceRedetectApplyRequest
{
    /// <summary>
    /// The keys of the accepted proposals; required (an empty list applies nothing), so the holds that changed since the
    /// plan are always checked and their proposals dropped as stale.
    /// </summary>
    [OpenApiRequired]
    public IReadOnlyList<string>? Accepted { get; set; }
}
