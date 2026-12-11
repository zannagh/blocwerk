// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// One HTTP/2 POST to Apple per send (<c>/3/device/{token}</c> on the production or sandbox gateway), with the provider
/// token, topic, push type, priority and collapse id as headers, and Apple's answer mapped to an <see cref="ApnsOutcome"/>.
/// Plain <see cref="HttpClient"/>: no APNs library. Never throws for an answer or a network error.
/// </summary>
public sealed class ApnsClient
{
    /// <summary>The production gateway.</summary>
    public static readonly Uri ProductionHost = new("https://api.push.apple.com");

    /// <summary>The sandbox gateway, for builds run from Xcode.</summary>
    public static readonly Uri SandboxHost = new("https://api.sandbox.push.apple.com");

    private readonly HttpClient http;
    private readonly ApnsProviderToken providerToken;
    private readonly string topic;

    public ApnsClient(HttpClient http, ApnsProviderToken providerToken, string topic)
    {
        this.http = http;
        this.providerToken = providerToken;
        this.topic = topic;
    }

    /// <summary>Sends one notification.</summary>
    public async Task<ApnsSendResult> SendAsync(ApnsSendJob job, CancellationToken ct)
    {
        var bearer = providerToken.Get();
        using var request = BuildRequest(job, bearer);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return new ApnsSendResult(ApnsOutcome.Delivered, (int)response.StatusCode, null, bearer);
            }

            var reason = await ReadReasonAsync(response, ct);
            return new ApnsSendResult(Classify(response.StatusCode, reason), (int)response.StatusCode, reason, bearer);
        }
        catch (HttpRequestException ex)
        {
            return new ApnsSendResult(ApnsOutcome.Retry, null, ex.Message, bearer);
        }
    }

    /// <summary>What an answer means. Public for the tests.</summary>
    public static ApnsOutcome Classify(HttpStatusCode status, string? reason) => status switch
    {
        HttpStatusCode.Gone => ApnsOutcome.Unregistered,
        HttpStatusCode.BadRequest when reason is "BadDeviceToken" or "DeviceTokenNotForTopic" => ApnsOutcome.Unregistered,
        HttpStatusCode.Forbidden when reason is "ExpiredProviderToken" => ApnsOutcome.ProviderTokenExpired,
        HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or HttpStatusCode.ServiceUnavailable => ApnsOutcome.Retry,
        _ => ApnsOutcome.Dropped,
    };

    private HttpRequestMessage BuildRequest(ApnsSendJob job, string bearer)
    {
        var host = job.Environment == ApnsEnvironment.Sandbox ? SandboxHost : ProductionHost;
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(host, $"/3/device/{job.Token}"))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new StringContent(job.PayloadJson, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", bearer);
        request.Headers.TryAddWithoutValidation("apns-topic", topic);
        request.Headers.TryAddWithoutValidation("apns-push-type", "alert");
        request.Headers.TryAddWithoutValidation("apns-priority", "10");
        request.Headers.TryAddWithoutValidation("apns-collapse-id", job.CollapseId);
        return request;
    }

    private static async Task<string?> ReadReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(text);
            return json.RootElement.TryGetProperty("reason", out var reason) ? reason.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
