// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.View3D;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>What a 3D view session may request: its wall's 3D page and 3D data, the circuit and static files; nothing else.</summary>
public sealed class View3DViewerPathsTests
{
    private static readonly Guid Wall = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Theory]
    [InlineData("GET", "/walls/11111111-1111-1111-1111-111111111111/3d")]
    [InlineData("GET", "/api/walls/11111111-1111-1111-1111-111111111111/d/view3d/abc")]
    [InlineData("GET", "/api/walls/11111111-1111-1111-1111-111111111111/a/abc/640")]
    [InlineData("GET", "/api/walls/11111111-1111-1111-1111-111111111111/geometry/m/textures/f")]
    [InlineData("HEAD", "/api/walls/11111111-1111-1111-1111-111111111111/geometry/m/splat")]
    [InlineData("POST", "/_blazor/negotiate")]
    [InlineData("GET", "/_framework/blazor.web.js")]
    [InlineData("GET", "/lib/three/three.module.js")]
    [InlineData("GET", "/Blocwerk.Web.styles.css")]
    [InlineData("GET", "/favicon.ico")]
    public void ItsWalls3DPageAndData_AreAllowed(string method, string path)
    {
        Assert.True(View3DViewerPaths.Allows(Request(method, path), Wall));
    }

    [Theory]
    [InlineData("GET", "/walls/11111111-1111-1111-1111-111111111111")]
    [InlineData("GET", "/walls/11111111-1111-1111-1111-111111111111/boulders/x")]
    [InlineData("GET", "/walls/22222222-2222-2222-2222-222222222222/3d")]
    [InlineData("GET", "/api/walls/22222222-2222-2222-2222-222222222222/d/view3d/abc")]
    [InlineData("GET", "/api/walls/11111111-1111-1111-1111-111111111111/d/boulders/abc")]
    [InlineData("GET", "/api/walls/11111111-1111-1111-1111-111111111111/changes")]
    [InlineData("GET", "/api/v1/me/profile")]
    [InlineData("POST", "/api/walls/11111111-1111-1111-1111-111111111111/a/abc")]
    [InlineData("GET", "/profile")]
    [InlineData("GET", "/")]
    [InlineData("GET", "/walls")]
    [InlineData("GET", "/media/secret.css")]
    public void EverythingElse_IsRefused(string method, string path)
    {
        Assert.False(View3DViewerPaths.Allows(Request(method, path), Wall));
    }

    private static HttpRequest Request(string method, string path)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Path = path;
        return http.Request;
    }
}
