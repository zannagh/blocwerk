// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Microsoft.IdentityModel.Tokens;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>The request the APNs client sends, how Apple's answers are read, and the provider token. No real Apple calls.</summary>
public sealed class ApnsClientTests
{
    [Fact]
    public async Task Send_PostsHttp2ToTheDeviceWithTheApnsHeaders()
    {
        var apple = new ScriptedApple();
        var (client, _) = ApnsTestData.Client(apple);
        var token = ApnsTestData.Token(1);

        var result = await client.SendAsync(ApnsTestData.Job(Guid.NewGuid(), token, ApnsEnvironment.Sandbox), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Delivered, result.Outcome);
        var (request, body) = Assert.Single(apple.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.sandbox.push.apple.com/3/device/{token}", request.RequestUri!.ToString());
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionExact, request.VersionPolicy);
        Assert.Equal("bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal(ApnsOptions.DefaultTopic, request.Headers.GetValues("apns-topic").Single());
        Assert.Equal("alert", request.Headers.GetValues("apns-push-type").Single());
        Assert.Equal("10", request.Headers.GetValues("apns-priority").Single());
        Assert.Equal("tag-1", request.Headers.GetValues("apns-collapse-id").Single());
        Assert.Equal("""{"aps":{}}""", body);
    }

    [Fact]
    public async Task Send_ToAProductionToken_UsesTheProductionGateway()
    {
        var apple = new ScriptedApple();
        var (client, _) = ApnsTestData.Client(apple);

        await client.SendAsync(ApnsTestData.Job(Guid.NewGuid(), ApnsTestData.Token(2)), CancellationToken.None);

        Assert.Equal("api.push.apple.com", apple.Requests.Single().Request.RequestUri!.Host);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone, "Unregistered", ApnsOutcome.Unregistered)]
    [InlineData(HttpStatusCode.BadRequest, "BadDeviceToken", ApnsOutcome.Unregistered)]
    [InlineData(HttpStatusCode.BadRequest, "DeviceTokenNotForTopic", ApnsOutcome.Unregistered)]
    [InlineData(HttpStatusCode.BadRequest, "PayloadTooLarge", ApnsOutcome.Dropped)]
    [InlineData(HttpStatusCode.Forbidden, "ExpiredProviderToken", ApnsOutcome.ProviderTokenExpired)]
    [InlineData(HttpStatusCode.Forbidden, "InvalidProviderToken", ApnsOutcome.Dropped)]
    [InlineData(HttpStatusCode.TooManyRequests, "TooManyRequests", ApnsOutcome.Retry)]
    [InlineData(HttpStatusCode.InternalServerError, "InternalServerError", ApnsOutcome.Retry)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ServiceUnavailable", ApnsOutcome.Retry)]
    public async Task Send_ReadsAppleAnswers(HttpStatusCode status, string reason, ApnsOutcome expected)
    {
        var (client, _) = ApnsTestData.Client(new ScriptedApple((status, reason)));

        var result = await client.SendAsync(ApnsTestData.Job(Guid.NewGuid(), ApnsTestData.Token(3)), CancellationToken.None);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal((int)status, result.Status);
        Assert.Equal(reason, result.Reason);
    }

    [Fact]
    public async Task Send_ANetworkError_IsARetry()
    {
        var (client, _) = ApnsTestData.Client(new ThrowingHandler());

        var result = await client.SendAsync(ApnsTestData.Job(Guid.NewGuid(), ApnsTestData.Token(4)), CancellationToken.None);

        Assert.Equal(ApnsOutcome.Retry, result.Outcome);
    }

    [Fact]
    public void ProviderToken_IsAnEs256JwtOfTheTeamAndKey_ThatVerifies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var clock = new MutableTestClock(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
        using var token = new ApnsProviderToken(ECDsa.Create(key.ExportParameters(true)), " KEY1234567 ", "TEAM123456", clock);

        var parts = token.Get().Split('.');

        Assert.Equal(3, parts.Length);
        using var header = JsonDocument.Parse(Base64UrlEncoder.Decode(parts[0]));
        Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("KEY1234567", header.RootElement.GetProperty("kid").GetString());
        using var claims = JsonDocument.Parse(Base64UrlEncoder.Decode(parts[1]));
        Assert.Equal("TEAM123456", claims.RootElement.GetProperty("iss").GetString());
        Assert.Equal(1_800_000_000, claims.RootElement.GetProperty("iat").GetInt64());
        var signed = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        Assert.True(key.VerifyData(signed, Base64UrlEncoder.DecodeBytes(parts[2]), HashAlgorithmName.SHA256));
    }

    [Fact]
    public void ProviderToken_IsReusedFor50Minutes_ThenMadeAgain_AndAtOnceAfterInvalidate()
    {
        var clock = new MutableTestClock(DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));
        using var token = new ApnsProviderToken(ECDsa.Create(ECCurve.NamedCurves.nistP256), "KEY1234567", "TEAM123456", clock);
        var first = token.Get();

        clock.Advance(TimeSpan.FromMinutes(49));
        Assert.Equal(first, token.Get());

        clock.Advance(TimeSpan.FromMinutes(1));
        var second = token.Get();
        Assert.NotEqual(first, second);

        token.Invalidate(second);
        Assert.NotEqual(second, token.Get());
    }

    [Fact]
    public void ProviderToken_InvalidatedWithAStaleToken_IsKept()
    {
        using var token = new ApnsProviderToken(ECDsa.Create(ECCurve.NamedCurves.nistP256), "KEY1234567", "TEAM123456");
        var stale = token.Get();
        token.Invalidate(stale);
        var fresh = token.Get();

        // A second send refused with the old token, answered after the first renewal, must not mint a third.
        token.Invalidate(stale);

        Assert.NotEqual(stale, fresh);
        Assert.Equal(fresh, token.Get());
    }

    [Fact]
    public void Payload_CarriesTheAlertTheLinkAndTheInstance_AndNothingElse()
    {
        var json = ApnsPayload.Build(new Services.PushPayload("Wall A", "Ana sent Crimpy.", "/walls/1/boulders/2", "ascent-2"), "https://blocwerk.test");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("Wall A", root.GetProperty("aps").GetProperty("alert").GetProperty("title").GetString());
        Assert.Equal("Ana sent Crimpy.", root.GetProperty("aps").GetProperty("alert").GetProperty("body").GetString());
        Assert.Equal("ascent-2", root.GetProperty("aps").GetProperty("thread-id").GetString());
        Assert.Equal("/walls/1/boulders/2", root.GetProperty("url").GetString());
        Assert.Equal("https://blocwerk.test", root.GetProperty("instance").GetString());
        Assert.Equal(["aps", "url", "tag", "instance"], root.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void CollapseId_IsCutTo64Bytes()
    {
        Assert.Equal("short", ApnsPayload.CollapseId("short"));
        Assert.Equal(64, Encoding.UTF8.GetByteCount(ApnsPayload.CollapseId(new string('ä', 40))));
    }
}
