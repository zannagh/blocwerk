// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace Blocwerk.Core.Tests;

public class LostFormPageTests
{
    [Theory]
    [InlineData("/account/password", "document", true, true)]
    [InlineData("/account/password", "document", false, false)]
    [InlineData("/api/offline/attempts", "document", true, false)]
    [InlineData("/account/password", "empty", true, false)]
    public async Task OnlyAPagesRefusedForm_GetsTheNotice_AndKeepsItsStatus(string path, string dest, bool tokenRefused, bool shown)
    {
        var http = Request(path, dest, tokenRefused ? new AntiforgeryValidationFailedResult() : new BadRequestResult());

        await LostFormPage.WriteAsync(http);

        Assert.Equal(shown, http.Response.Body.Length > 0);
        Assert.Equal(400, http.Response.StatusCode);
    }

    [Theory]
    [InlineData("https://blocwerk.test/oauth-select?returnUrl=%2Fwalls&keep=0", "/oauth-select?returnUrl=%2Fwalls&amp;keep=0")]
    [InlineData("https://elsewhere.test/oauth-select", "/")]
    [InlineData("https://blocwerk.test//elsewhere.test/", "/")]
    [InlineData("javascript:alert(1)", "/")]
    [InlineData("", "/")]
    public async Task TheWayBack_IsTheFormsOwnPage_AndNeverAnotherSite(string referer, string href)
    {
        var http = Request("/account/password", "document", new AntiforgeryValidationFailedResult());
        http.Request.Headers.Referer = referer;

        Assert.Contains($"<a href=\"{href}\">", await PageAsync(http));
    }

    [Fact]
    public async Task AfterASignUp_TheAccountIsThere_SoItLeadsToTheSignIn()
    {
        var http = Request("/account/password", "document", new AntiforgeryValidationFailedResult());
        http.Request.Headers.Referer = "https://blocwerk.test/signup?returnUrl=%2Fwalls";

        var page = await PageAsync(http);

        Assert.Contains("<a href=\"/oauth-select?returnUrl=%2Fwalls\">Sign in</a>", page);
        Assert.Contains("Your account is ready.", page);
        Assert.DoesNotContain("Nothing was changed.", page);
    }

    private static async Task<string> PageAsync(HttpContext http)
    {
        await LostFormPage.WriteAsync(http);
        http.Response.Body.Position = 0;
        return await new StreamReader(http.Response.Body).ReadToEndAsync();
    }

    private static DefaultHttpContext Request(string path, string dest, IActionResult result)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Host = new HostString("blocwerk.test");
        http.Request.Path = path;
        http.Request.Headers["Sec-Fetch-Dest"] = dest;
        http.Response.StatusCode = 400;
        http.Response.Body = new MemoryStream();
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        new LostFormPage().OnResultExecuting(new ResultExecutingContext(action, [], result, new object()));
        return http;
    }
}
