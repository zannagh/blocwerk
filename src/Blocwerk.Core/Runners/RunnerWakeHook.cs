// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Posts one wake or release call to the configured hook (<see cref="RunnerWakeOptions.Url"/>) with the bearer token, and
/// says how it went. Never throws for the hook's sake: an unreachable hook is a <see cref="RunnerWakeCallResult.Retry"/>.
/// </summary>
public sealed class RunnerWakeHook(IHttpClientFactory clients, RunnerWakeOptions options, string instance, ILogger<RunnerWakeHook> logger)
{
    /// <summary>The name of the hook's <see cref="HttpClient"/>.</summary>
    public const string HttpClientName = "runner-wake";

    /// <summary>Asks the hook to switch the scan computer on for <paramref name="jobs"/> waiting jobs of <paramref name="reason"/>.</summary>
    public Task<RunnerWakeCallResult> WakeAsync(Guid requestId, string reason, int jobs, CancellationToken ct) =>
        PostAsync(new Dictionary<string, object> { ["action"] = "wake", ["instance"] = instance, ["requestId"] = requestId, ["reason"] = reason, ["jobs"] = jobs }, ct);

    /// <summary>
    /// Tells the hook that this server no longer needs the scan computer it woke for <paramref name="requestId"/>. The body
    /// names the instance as the wake does, so a hook serving several servers knows whose release it is.
    /// </summary>
    public Task<RunnerWakeCallResult> ReleaseAsync(Guid requestId, CancellationToken ct) =>
        PostAsync(new Dictionary<string, object> { ["action"] = "release", ["instance"] = instance, ["requestId"] = requestId }, ct);

    private async Task<RunnerWakeCallResult> PostAsync(Dictionary<string, object> body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Url) { Content = JsonContent.Create(body) };
        if (options.Token is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        // A client per call; each try has its own timeout (above), so the client's own is off.
        var http = clients.CreateClient(HttpClientName);
        http.Timeout = Timeout.InfiniteTimeSpan;
        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            var status = (int)response.StatusCode;
            if (status is >= 200 and < 300)
            {
                return RunnerWakeCallResult.Accepted;
            }

            logger.LogWarning("The wake hook answered {Status} to {Action}", status, body["action"]);
            return status >= 500 ? RunnerWakeCallResult.Retry : RunnerWakeCallResult.Refused;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("The wake hook could not be reached for {Action}: {Error}", body["action"], ex.Message);
            return RunnerWakeCallResult.Retry;
        }
    }
}
