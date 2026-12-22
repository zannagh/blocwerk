// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests;

public class NotFoundPageTests
{
    [Theory]
    [InlineData("GET", "/nothing-here", "document", 404, true)]
    [InlineData("GET", "/api/v1/nothing-here", "document", 404, false)]
    [InlineData("GET", "/nothing-here.js", "script", 404, false)]
    [InlineData("GET", "/nothing-here", "empty", 404, false)]
    [InlineData("POST", "/nothing-here", "document", 404, false)]
    [InlineData("GET", "/walls", "document", 403, false)]
    public async Task OnlyAPageThatDoesNotExist_GetsTheNotice_AndKeepsItsStatus(
        string method, string path, string dest, int status, bool shown)
    {
        var http = Request(method, path, dest, status);

        await NotFoundPage.WriteAsync(http);

        Assert.Equal(shown, http.Response.Body.Length > 0);
        Assert.Equal(status, http.Response.StatusCode);
    }

    [Theory]
    [InlineData("text/html,application/xhtml+xml,*/*;q=0.8", true)]
    [InlineData("text/html; blazor-enhanced-nav=on", false)]
    [InlineData("*/*", false)]
    public async Task APageLoadedThroughTheServiceWorker_GetsTheNotice_AScriptDoesNot(string accept, bool shown)
    {
        var http = Request("GET", "/nothing-here", "empty", 404);
        http.Request.Headers.Accept = accept;

        await NotFoundPage.WriteAsync(http);

        Assert.Equal(shown, http.Response.Body.Length > 0);
    }

    [Fact]
    public async Task AnAnswerThatIsThereAlready_IsLeftAlone()
    {
        var http = Request("GET", "/nothing-here", "document", 404);
        http.Response.ContentType = "text/html";

        await NotFoundPage.WriteAsync(http);

        Assert.Equal(0, http.Response.Body.Length);
    }

    private static DefaultHttpContext Request(string method, string path, string dest, int status)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Path = path;
        http.Request.Headers["Sec-Fetch-Dest"] = dest;
        http.Response.StatusCode = status;
        http.Response.Body = new MemoryStream();
        return http;
    }
}
