// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.Json;
using Blocwerk.Core.Configuration;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>/.well-known/assetlinks.json and the fingerprints it is made from.</summary>
public class AndroidAssetLinksTests
{
    private const string Download =
        "00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF";

    private const string Store =
        "FF:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:00";

    [Fact]
    public void WithFingerprints_TheFileNamesThePackageAndEachKey()
    {
        var controller = Controller($"{Download.ToLowerInvariant()}, {Store.Replace(":", string.Empty)},{Download}");

        var result = Assert.IsType<JsonResult>(controller.Get());

        const string relation = """["delegate_permission/common.handle_all_urls"]""";
        var target = $$"""{"namespace":"android_app","package_name":"me.zannagh.blocwerk","sha256_cert_fingerprints":["{{Download}}","{{Store}}"]}""";
        Assert.Equal($$"""[{"relation":{{relation}},"target":{{target}}}]""", JsonSerializer.Serialize(result.Value));
        Assert.Equal("public, max-age=3600", controller.Response.Headers.CacheControl.ToString());
        Assert.NotNull(typeof(AndroidAssetLinksController).GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void WithoutFingerprints_ThereIsNoFile(string? setting)
    {
        Assert.IsType<NotFoundResult>(Controller(setting).Get());
    }

    [Fact]
    public void AListInTheSettings_IsReadToo()
    {
        var settings = Settings(new()
        {
            ["Blocwerk:AndroidApp:CertFingerprints:0"] = Download,
            ["Blocwerk:AndroidApp:CertFingerprints:1"] = Store,
        });

        Assert.Equal([Download, Store], settings.AndroidCertFingerprints);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("00:11:22")]
    [InlineData("SHA256: 00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF:00:11:22:33:44:55:66:77:88:99:AA:BB:CC:DD:EE:FF")]
    [InlineData("0011:2233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF")]
    [InlineData("GG112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF")]
    public void AValueThatIsNoFingerprint_StopsTheStart(string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Controller($"{Download},{value}"));

        Assert.Contains("BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS", error.Message);
        Assert.Contains("is not a SHA-256 certificate fingerprint", error.Message);
    }

    private static AndroidAssetLinksController Controller(string? setting) =>
        new(Settings(new() { ["Blocwerk:AndroidApp:CertFingerprints"] = setting }))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    private static BlocwerkSettings Settings(Dictionary<string, string?> values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
}
