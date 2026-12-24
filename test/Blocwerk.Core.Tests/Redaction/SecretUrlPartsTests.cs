// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Blocwerk.Web.Redaction;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Blocwerk.Core.Tests.Redaction;

/// <summary>Link tokens and sign-in codes in an address reach neither a log line nor a trace; everything else stays readable.</summary>
public sealed class SecretUrlPartsTests
{
    private const string Secret = "s3cr3t-T0ken_x";

    [Theory]
    [InlineData("/join/{0}", "/join/REDACTED")]
    [InlineData("/api/v1/join/{0}", "/api/v1/join/REDACTED")]
    [InlineData("/visit/{0}/start", "/visit/REDACTED/start")]
    [InlineData("/api/v1/visit/{0}", "/api/v1/visit/REDACTED")]
    [InlineData("/walls/1/shared/{0}", "/walls/1/shared/REDACTED")]
    [InlineData("/walls/1/boulders/2/shared/{0}?view=x", "/walls/1/boulders/2/shared/REDACTED?view=x")]
    [InlineData("/walls/1/Shared/{0}/3d", "/walls/1/Shared/REDACTED/3d")]
    [InlineData("/api/walls/1/visits/{0}/avatars/7", "/api/walls/1/visits/REDACTED/avatars/7")]
    [InlineData("/api/walls/1/visits/{0}/boulders/2/comments", "/api/walls/1/visits/REDACTED/boulders/2/comments")]
    [InlineData("/join//{0}", "/join//REDACTED")]
    [InlineData("?returnUrl=%2Fwalls%3Ftoken={0}", "?returnUrl=%2Fwalls%3Ftoken=REDACTED")]
    [InlineData("/kiosk/approve/{0}", "/kiosk/approve/REDACTED")]
    [InlineData("https://api.push.apple.com/3/device/{0}", "https://api.push.apple.com/3/device/REDACTED")]
    [InlineData("?w=640&token={0}", "?w=640&token=REDACTED")]
    [InlineData("token={0}&w=640", "token=REDACTED&w=640")]
    [InlineData("/account/callback?code={0}%2Fy&state={0}", "/account/callback?code=REDACTED&state=REDACTED")]
    [InlineData("/_blazor?id={0}", "/_blazor?id=REDACTED")]
    [InlineData("?code_challenge={0}&w=1", "?code_challenge=REDACTED&w=1")]
    [InlineData("?ticket={0}&w=1", "?ticket=REDACTED&w=1")]
    [InlineData("?reauth={0}&w=1", "?reauth=REDACTED&w=1")]
    [InlineData("?access_token={0}&w=1", "?access_token=REDACTED&w=1")]
    [InlineData("?email={0}&w=1", "?email=REDACTED&w=1")]
    [InlineData("/account/login?returnUrl=%2Fjoin%2F{0}", "/account/login?returnUrl=%2Fjoin%2FREDACTED")]
    [InlineData("?returnUrl=%2Fwalls%2F1%2Fshared%2F{0}%2F3d%3Fmode%3Dx", "?returnUrl=%2Fwalls%2F1%2Fshared%2FREDACTED%2F3d%3Fmode%3Dx")]
    [InlineData("?returnUrl=%2Fa%3FreturnUrl%3D%252Fvisit%252F{0}", "?returnUrl=%2Fa%3FreturnUrl%3D%252Fvisit%252FREDACTED")]
    [InlineData("?returnUrl=%2Fwalls%2F1%2F3d%3Fvt%3D{0}%26boulder%3D2", "?returnUrl=%2Fwalls%2F1%2F3d%3Fvt%3DREDACTED%26boulder%3D2")]
    [InlineData("Opened https://site.example/join/{0} twice", "Opened https://site.example/join/REDACTED twice")]
    public void ASecretPart_IsHidden_TheRestStays(string address, string expected) =>
        Assert.Equal(expected, SecretUrlParts.Redact(string.Format(CultureInfo.InvariantCulture, address, Secret)));

    [Theory]
    [InlineData("/walls/1/visit-links")]
    [InlineData("/api/v1/walls/1/boulders/2")]
    [InlineData("/api/runners/1/shared")]
    [InlineData("?page=2&view=boulders&boulder=3")]
    [InlineData("plain words")]
    public void AnAddressWithoutASecret_IsLeftAlone(string address) => Assert.Same(address, SecretUrlParts.Redact(address));

    /// <summary>A real request through the real server, logged at every level and traced as the site traces it.</summary>
    [Fact]
    public async Task ARequest_LeavesNoTokenInItsLogLines_NorInItsTrace()
    {
        var (sink, spans) = (new ListSink(), new ConcurrentQueue<Activity>());
        await using var serilog = new LoggerConfiguration().MinimumLevel.Verbose()
            .Enrich.FromLogContext().Enrich.With<SecretUrlLogEnricher>().WriteTo.Sink(sink).CreateLogger();
        await using (var app = Site(serilog, spans))
        {
            await app.StartAsync();
            var root = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient();
            (await client.GetAsync($"{root}/visit/{Secret}/traced?token={Secret}&w=1")).EnsureSuccessStatusCode();
            await app.StopAsync();
        }

        // The request lines, the path attached to every line of the request and our own line are all there, without it.
        var lines = sink.Events.Select(e => e.RenderMessage(CultureInfo.InvariantCulture) + string.Join(' ', e.Properties.Values)).ToList();
        Assert.Contains(lines, l => l.Contains("Request starting", StringComparison.Ordinal) && l.Contains("/visit/REDACTED/traced", StringComparison.Ordinal));
        Assert.Contains(sink.Events, e => e.Properties.TryGetValue("RequestPath", out var path) && path.ToString() == "\"/visit/REDACTED/traced\"");
        Assert.Contains(lines, l => l.Contains("Own line: \"/visit/REDACTED/traced\" [\"/visit/REDACTED/traced\"] \"http://site.example/visit/REDACTED/traced\"", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains(Secret, StringComparison.Ordinal));

        var tags = Assert.Single(spans).TagObjects.ToDictionary(t => t.Key, t => t.Value?.ToString());
        Assert.Equal(("/visit/REDACTED/traced", "/visit/REDACTED/traced"), (tags["url.path"], tags["http.request.path"]));
        Assert.DoesNotContain(tags.Values, v => v?.Contains(Secret, StringComparison.Ordinal) == true);
    }

    /// <summary>
    /// The server's own two lines about each request, at the level the site logs them: both are written, with the address
    /// masked. They hold it in properties, which the enricher cleans; should an update of the framework write it another
    /// way, this fails.
    /// </summary>
    [Theory]
    [InlineData("/join/" + Secret, "/join/REDACTED")]
    [InlineData("/visit/" + Secret, "/visit/REDACTED")]
    [InlineData("/walls/shared/" + Secret, "/walls/shared/REDACTED")]
    [InlineData("/walls/0b6e4c1e-6a53-4f3e-9f0e-2f1f0f6f7a11/shared/" + Secret + "/3d?token=" + Secret, "/walls/0b6e4c1e-6a53-4f3e-9f0e-2f1f0f6f7a11/shared/REDACTED/3d?token=REDACTED")]
    public async Task TheServersRequestStartingAndFinishedLines_AreThere_AndMasked(string address, string masked)
    {
        var sink = new ListSink();
        await using var serilog = new LoggerConfiguration().MinimumLevel.Information()
            .Enrich.FromLogContext().Enrich.With<SecretUrlLogEnricher>().WriteTo.Sink(sink).CreateLogger();
        await using (var app = Site(serilog, new()))
        {
            await app.StartAsync();
            var root = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient();
            using var answer = await client.GetAsync(root + address); // no such page in this small site; the lines are the same
            await app.StopAsync();
        }

        var lines = sink.Events
            .Where(e => e.Level == LogEventLevel.Information
                && e.Properties.GetValueOrDefault("SourceContext")?.ToString() == "\"Microsoft.AspNetCore.Hosting.Diagnostics\"")
            .Select(e => e.RenderMessage(CultureInfo.InvariantCulture)).ToList();
        foreach (var start in new[] { "Request starting ", "Request finished " })
        {
            var line = Assert.Single(lines, l => l.StartsWith(start, StringComparison.Ordinal));
            Assert.Contains(masked, line.Replace("\"", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        }

        Assert.DoesNotContain(sink.Events, e => (e.RenderMessage(CultureInfo.InvariantCulture) + string.Join(' ', e.Properties.Values)).Contains(Secret, StringComparison.Ordinal));
    }

    /// <summary>The site's own start-up registers both: the log one after every other enricher, the trace one before the exporter.</summary>
    [Fact]
    public void TheSite_UsesBoth()
    {
        var program = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Program.cs"));
        var enricher = program.IndexOf(".Enrich.With<SecretUrlLogEnricher>()", StringComparison.Ordinal);
        Assert.True(enricher > 0);
        Assert.Equal(program.LastIndexOf(".Enrich.", StringComparison.Ordinal), enricher);
        var processor = program.IndexOf(".AddProcessor(new SecretUrlTraceProcessor())", StringComparison.Ordinal);
        Assert.InRange(processor, 1, program.IndexOf("tracing.AddOtlpExporter()", StringComparison.Ordinal));
    }

    private static WebApplication Site(Serilog.ILogger serilog, ConcurrentQueue<Activity> spans)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Host.UseSerilog(serilog);
        builder.Services.AddOpenTelemetry().WithTracing(tracing => tracing
            .SetSampler(new AlwaysOnSampler()) // the test's own client may send a parent that is not recorded
            .AddAspNetCoreInstrumentation(o => o.EnrichWithHttpRequest = (activity, request) => activity.SetTag("http.request.path", request.Path))
            .AddProcessor(new SecretUrlTraceProcessor())
            .AddProcessor(new SimpleActivityExportProcessor(new ListExporter(spans))));
        var app = builder.Build();
        app.MapGet("/visit/{token}/traced", (HttpContext http, ILogger<SecretUrlPartsTests> log) =>
        {
            log.LogWarning("Own line: {Path} {Parts} {Uri}", http.Request.Path.Value, new[] { http.Request.Path.Value }, new Uri($"http://site.example{http.Request.Path}"));
            return Results.Ok();
        });
        return app;
    }

    private sealed class ListSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    private sealed class ListExporter(ConcurrentQueue<Activity> spans) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var span in batch)
            {
                // The runner's other tests make requests of their own meanwhile. (The route's own parameter reads as hidden too.)
                if (span.TagObjects.Any(t => t.Key == "http.route" && t.Value is "/visit/REDACTED/traced"))
                {
                    spans.Enqueue(span);
                }
            }

            return ExportResult.Success;
        }
    }
}
