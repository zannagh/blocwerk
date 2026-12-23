// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// One browser against the in-memory server: its own cookie jar, no redirects followed, so every hop of a round trip
/// is a visible step. Two of these are two people.
/// </summary>
internal sealed partial class TestBrowser : IDisposable
{
    private readonly CookieContainer jar = new();
    private readonly HttpClient client;

    public TestBrowser(HttpMessageHandler server, Uri origin)
    {
        Origin = origin;
        client = new HttpClient(new JarHandler(jar, server)) { BaseAddress = origin };
    }

    public Uri Origin { get; }

    public Task<HttpResponseMessage> GetAsync(string pathAndQuery) => client.GetAsync(pathAndQuery);

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request) => client.SendAsync(request);

    public Task<HttpResponseMessage> PostFormAsync(string path, IReadOnlyDictionary<string, string> form) =>
        client.PostAsync(path, new FormUrlEncodedContent(form));

    /// <summary>The value of the cookie <paramref name="name"/> this browser holds, or null.</summary>
    public string? Cookie(string name) =>
        jar.GetAllCookies().FirstOrDefault(c => c.Name == name && !c.Expired)?.Value;

    /// <summary>Gives this browser a cookie of the server's.</summary>
    public void SetCookie(string name, string value) => jar.Add(Origin, new Cookie(name, value, "/"));

    /// <summary>When the cookie <paramref name="name"/> runs out; the smallest time for one that goes with the browser.</summary>
    public DateTime CookieExpires(string name) => jar.GetAllCookies().Single(c => c.Name == name && !c.Expired).Expires;

    /// <summary>Whether this browser holds any live cookie whose name starts with <paramref name="prefix"/>.</summary>
    public bool HasCookieStartingWith(string prefix) =>
        jar.GetAllCookies().Any(c => c.Name.StartsWith(prefix, StringComparison.Ordinal) && !c.Expired);

    /// <summary>
    /// Fetches an antiforgery request token the way a rendered form carries one (the cookie half lands in the jar).
    /// </summary>
    public async Task<string> AntiforgeryTokenAsync()
    {
        var page = await client.GetStringAsync(OAuthFlowTestHost.AntiforgeryPath);
        return TokenPattern().Match(page).Groups[1].Value;
    }

    public void Dispose() => client.Dispose();

    [GeneratedRegex("token=(.+)$")]
    private static partial Regex TokenPattern();

    private sealed class JarHandler(CookieContainer jar, HttpMessageHandler server) : DelegatingHandler(server)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var header = jar.GetCookieHeader(request.RequestUri!);
            if (!string.IsNullOrEmpty(header))
            {
                request.Headers.Add("Cookie", header);
            }

            var response = await base.SendAsync(request, ct);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var setCookie in setCookies)
                {
                    jar.SetCookies(request.RequestUri!, setCookie);
                }
            }

            return response;
        }
    }
}
