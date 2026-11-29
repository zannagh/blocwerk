// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Blocwerk.Core.Tests.AppleSignIn;

/// <summary>The web audience follows the Services ID the web flow signs in with, unless configured outright.</summary>
public sealed class AppleSignInSettingsTests
{
    [Fact]
    public void TheWebAudience_IsTheServicesIdVariable()
    {
        var settings = Build(new() { [AppleSignInSettings.ServicesIdVariable] = " com.example.blocwerk.web " });

        Assert.Equal<string[]>(["com.example.blocwerk.web"], settings.WebAudiences);
        Assert.Equal<string[]>([AppleSignInSettings.IosBundleId], settings.AllowedAudiences);
    }

    [Fact]
    public void WithoutTheVariable_TheWebAudienceIsTheBuiltInServicesId()
    {
        Assert.Equal<string[]>([AppleSignInSettings.WebServicesId], Build([]).WebAudiences);
    }

    [Fact]
    public void ConfiguredWebAudiences_ReplaceTheDefault()
    {
        var settings = Build(new()
        {
            [AppleSignInSettings.ServicesIdVariable] = "com.example.blocwerk.web",
            ["AppleSignIn:WebAudiences:0"] = "com.example.one",
            ["AppleSignIn:WebAudiences:1"] = "com.example.two",
        });

        Assert.Equal<string[]>(["com.example.one", "com.example.two"], settings.WebAudiences);
    }

    private static AppleSignInSettings Build(Dictionary<string, string?> values)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(values);
        builder.AddAppleSignIn();
        return builder.Services.BuildServiceProvider().GetRequiredService<AppleSignInSettings>();
    }
}
