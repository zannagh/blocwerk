// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The instance switch for public walls: off unless set, and never on without the trusted-proxy check, because every
/// per-address limit depends on the client address being real.
/// </summary>
public sealed class PublicWallsSettingsTests
{
    [Fact]
    public void TheSwitch_IsOffByDefault()
    {
        var settings = new BlocwerkSettings(Configuration([]));

        Assert.False(settings.PublicWalls.Enabled);
        Assert.False(new BlocwerkSettings().PublicWalls.Enabled);
        Assert.False(PublicWallsSettings.Off.Enabled);
    }

    [Fact]
    public void SwitchedOn_WithNoTrustedProxy_StopsTheStart()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => new BlocwerkSettings(Configuration(new() { ["Blocwerk:PublicWalls:Enabled"] = "true" })));

        Assert.Contains("TrustedProxies", ex.Message, StringComparison.Ordinal);
        Assert.Contains(PublicWallsSettings.AllowUntrustedProxyVariable, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SwitchedOn_WithATrustedProxy_OrTheExplicitOptOut_Starts()
    {
        var listed = new BlocwerkSettings(Configuration(new()
        {
            ["Blocwerk:PublicWalls:Enabled"] = "true",
            ["Blocwerk:Server:TrustedProxies:0"] = "10.42.0.0/16",
        }));
        var optedOut = new BlocwerkSettings(Configuration(new()
        {
            ["Blocwerk:PublicWalls:Enabled"] = "true",
            ["Blocwerk:PublicWalls:AllowUntrustedProxy"] = "true",
        }));

        Assert.True(listed.PublicWalls.Enabled);
        Assert.False(listed.PublicWalls.AllowUntrustedProxy);
        Assert.True(optedOut.PublicWalls.Enabled);
    }

    [Fact]
    public void TheOptOutAlone_TurnsNothingOn()
    {
        var settings = new BlocwerkSettings(Configuration(new() { ["Blocwerk:PublicWalls:AllowUntrustedProxy"] = "true" }));

        Assert.False(settings.PublicWalls.Enabled);
    }

    [Theory]
    [InlineData("Blocwerk:PublicWalls:Enabled")]
    [InlineData("Blocwerk:PublicWalls:AllowUntrustedProxy")]
    public void AValueThatIsNotTrueOrFalse_StopsTheStart(string key)
    {
        Assert.Throws<InvalidOperationException>(() => new BlocwerkSettings(Configuration(new() { [key] = "yes" })));
    }

    [Fact]
    public void TheCheck_IsTheSameForValuesGivenDirectly()
    {
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(true, false, []));
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(true, false, ["10.0.0.2", "0.0.0.0/0"]));
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(true, false, ["10.0.0.2", "::/0"]));
        Assert.True(PublicWallsSettings.Checked(true, true, []).Enabled);
        Assert.True(PublicWallsSettings.Checked(true, false, ["10.0.0.2"]).Enabled);
        Assert.False(PublicWallsSettings.Checked(false, false, []).Enabled);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
