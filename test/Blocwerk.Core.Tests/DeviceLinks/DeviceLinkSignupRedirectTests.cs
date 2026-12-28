// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.DeviceLinks;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests.DeviceLinks;

/// <summary>"Create an account" in the app reaches the sign-up form; everything else keeps the sign-in form.</summary>
public sealed class DeviceLinkSignupRedirectTests
{
    private const string Query = "?state=abc&code_challenge=xyz&device=Phone&signup=1";

    private static HttpRequest Request(string path, string query)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        return context.Request;
    }

    [Fact]
    public void TheHint_SendsASignedOutVisitorToTheSignup_ThatReturnsToTheDeviceLink()
    {
        var location = DeviceLinkSignupRedirect.SignupLocation(Request("/device-link", Query));

        Assert.Equal($"/signup?returnUrl={Uri.EscapeDataString("/device-link" + Query)}", location);
    }

    [Theory]
    [InlineData("/device-link", "?state=abc&device=Phone")]
    [InlineData("/device-link", "?state=abc&signup=0")]
    [InlineData("/walls", Query)]
    public void WithoutTheHint_OrOnAnotherPage_TheSignInFormStays(string path, string query)
    {
        Assert.Null(DeviceLinkSignupRedirect.SignupLocation(Request(path, query)));
    }
}
