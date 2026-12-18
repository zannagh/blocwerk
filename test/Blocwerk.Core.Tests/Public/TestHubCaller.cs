// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A hub connection whose request is <paramref name="http"/>, for hub filter tests.</summary>
/// <param name="connectionId">The connection's id.</param>
/// <param name="http">The connection's request.</param>
internal sealed class TestHubCaller(string connectionId, HttpContext http) : HubCallerContext
{
    private readonly FeatureCollection features = FeaturesOf(http);

    /// <inheritdoc />
    public override string ConnectionId { get; } = connectionId;

    /// <inheritdoc />
    public override string? UserIdentifier => null;

    /// <inheritdoc />
    public override ClaimsPrincipal? User => http.User;

    /// <inheritdoc />
    public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

    /// <inheritdoc />
    public override IFeatureCollection Features => features;

    /// <inheritdoc />
    public override CancellationToken ConnectionAborted => CancellationToken.None;

    /// <inheritdoc />
    public override void Abort()
    {
    }

    private static FeatureCollection FeaturesOf(HttpContext http)
    {
        var collection = new FeatureCollection();
        collection.Set<IHttpContextFeature>(new TestHttpContextFeature { HttpContext = http });
        return collection;
    }
}
