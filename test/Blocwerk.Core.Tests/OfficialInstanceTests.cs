// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Web.Components.Pages.Landing;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>Blocwerk:OfficialInstance</c>: off by default; on, a first-time signed-out visitor at "/" gets the landing page; a device that signed in before still goes to sign-in. Kiosks and
/// signed-in people are sent on as before, and an instance without the setting keeps its "Get Started" page.
/// </summary>
public sealed class OfficialInstanceTests
{
    [Fact]
    public void OfficialInstance_IsOffByDefault_AndBindsFromConfiguration()
    {
        Assert.False(new BlocwerkSettings(Config(new())).OfficialInstance);
        Assert.True(new BlocwerkSettings(Config(new() { ["Blocwerk:OfficialInstance"] = "true" })).OfficialInstance);
        Assert.False(new BlocwerkSettings(Config(new() { ["Blocwerk:OfficialInstance"] = "nonsense" })).OfficialInstance);
        Assert.False(new BlocwerkSettings(Config(new() { ["Blocwerk:OfficialInstance"] = "" })).OfficialInstance);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("not a url", null)]
    [InlineData("http://apps.apple.com/app/id1", null)]
    [InlineData("https://apps.apple.com/app/id1", "https://apps.apple.com/app/id1")]
    public void AppStoreUrl_IsSetOnlyForAnHttpsAddress(string? value, string? expected)
    {
        var values = new Dictionary<string, string?>();
        if (value is not null)
        {
            values["Blocwerk:AppStoreUrl"] = value;
        }

        Assert.Equal(expected, new BlocwerkSettings(Config(values)).AppStoreUrl);
    }

    [Theory]
    [InlineData(false, false, false, false, HomeAnswer.GetStarted)]
    [InlineData(false, false, false, true, HomeAnswer.Login)]
    [InlineData(false, false, true, false, HomeAnswer.SignedIn)]
    [InlineData(false, true, false, false, HomeAnswer.Kiosk)]
    [InlineData(true, false, false, false, HomeAnswer.Landing)]
    [InlineData(true, false, false, true, HomeAnswer.Login)]
    [InlineData(true, false, true, false, HomeAnswer.SignedIn)]
    [InlineData(true, true, false, false, HomeAnswer.Kiosk)]
    [InlineData(true, true, true, true, HomeAnswer.Kiosk)]
    public void Home_AnswersByInstanceKioskSignInAndDevice(bool official, bool kiosk, bool signedIn, bool returning, HomeAnswer expected) =>
        Assert.Equal(expected, HomeEntry.Decide(official, kiosk, signedIn, returning));

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
