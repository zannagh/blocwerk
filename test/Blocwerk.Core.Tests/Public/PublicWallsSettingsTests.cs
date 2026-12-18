// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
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

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    [InlineData("0.0.0.0/1")]
    [InlineData("128.0.0.0/1")]
    [InlineData("64.0.0.0/7")]
    [InlineData("2000::/3")]
    [InlineData("fd00::/15")]
    public void AProxyNetworkThatIsTooWide_StopsTheStart_AloneOrBesideARealProxy(string wide)
    {
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(true, false, [wide]));
        var ex = Assert.Throws<InvalidOperationException>(
            () => PublicWallsSettings.Checked(true, false, ["10.0.0.2", wide]));
        Assert.Contains(wide, ex.Message, StringComparison.Ordinal);
        Assert.Contains("/8", ex.Message, StringComparison.Ordinal);
        Assert.True(PublicWallsSettings.Checked(true, true, [wide]).Enabled);
        Assert.False(PublicWallsSettings.Checked(false, false, [wide]).Enabled);
    }

    [Fact]
    public void ANarrowNetwork_AndASingleAddress_AreTrustedProxies()
    {
        Assert.True(PublicWallsSettings.Checked(true, false, ["10.0.0.0/8", "fd00:1::/16", "10.0.0.2", "::1"]).Enabled);
        Assert.Same(PublicWallsSwitch.Off, PublicWallsSwitch.Of(PublicWallsSettings.Off));
    }

    [Theory]
    [InlineData("::ffff:0.0.0.0/96")]
    [InlineData("::ffff:0.0.0.0/100")]
    [InlineData("::ffff:0.0.0.0/103")]
    [InlineData("::/16")]
    [InlineData("::/80")]
    public void AnIPv6NetworkThatHoldsEveryIPv4Sender_IsJudgedAsIPv4_AndStopsTheStart(string mapped)
    {
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(true, false, ["10.0.0.2", mapped]));
    }

    [Theory]
    [InlineData("::ffff:0.0.0.0/104")] // IPv4 0.0.0.0/8: on the allowed side, as a plain /8 is
    [InlineData("::ffff:10.0.0.0/104")]
    [InlineData("::ffff:10.0.0.2/128")]
    [InlineData("::ffff:10.0.0.2")]
    public void AnIPv4MappedProxy_AsNarrowAsAnIPv4OneMayBe_IsATrustedProxy(string mapped)
    {
        Assert.True(PublicWallsSettings.Checked(true, false, [mapped]).Enabled);
    }

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("::ffff:0.0.0.0/96")]
    public void StartUp_WithTheSwitchOn_AndAProxyListThatTrustsEverySender_Fails(string wide)
    {
        // Reading the settings is the start-up step that runs the check (ConfigureCoreServices builds them first).
        var ex = Assert.Throws<InvalidOperationException>(() => new BlocwerkSettings(Configuration(new()
        {
            ["Blocwerk:PublicWalls:Enabled"] = "true",
            ["Blocwerk:Server:TrustedProxies:0"] = "10.42.0.5",
            ["Blocwerk:Server:TrustedProxies:1"] = wide,
        })));

        Assert.Contains(wide, ex.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
