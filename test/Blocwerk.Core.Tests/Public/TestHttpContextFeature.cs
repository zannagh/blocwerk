// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A connection's request, as SignalR keeps it, for hub filter tests.</summary>
internal sealed class TestHttpContextFeature : IHttpContextFeature
{
    /// <inheritdoc />
    public HttpContext? HttpContext { get; set; }
}
