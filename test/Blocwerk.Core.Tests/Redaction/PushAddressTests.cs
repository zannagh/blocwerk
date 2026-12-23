// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Core.Tests.Apns;
using Blocwerk.Web.Redaction;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using WebPush;

namespace Blocwerk.Core.Tests.Redaction;

/// <summary>A sent push leaves the device's push token, or the browser's push address, neither in a log line nor in a trace.</summary>
public sealed class PushAddressTests
{
    private const string Secret = "s3cr3t-T0ken_x";

    /// <summary>Through the registered client, so with the framework's own lines about each call, at every level.</summary>
    [Fact]
    public async Task APushToAnIPhone_LeavesNoTokenInTheLog()
    {
        var sink = new ListSink();
        await using var serilog = new LoggerConfiguration().MinimumLevel.Verbose()
            .Enrich.FromLogContext().Enrich.With<SecretUrlLogEnricher>().WriteTo.Sink(sink).CreateLogger();
        var apple = new ScriptedApple();
        var services = new ServiceCollection().AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddSerilog(serilog));
        services.AddApns(new ConfigurationBuilder().Build(), staging: false);
        services.AddHttpClient(ApnsSenderBackgroundService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => apple);
        await using var provider = services.BuildServiceProvider();
        var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ApnsSenderBackgroundService.HttpClientName);
        var client = new ApnsClient(http, ApnsTestData.Client(apple).Token, ApnsOptions.DefaultTopic);
        var token = ApnsTestData.Token(7);

        Assert.Equal(ApnsOutcome.Delivered, (await client.SendAsync(ApnsTestData.Job(Guid.NewGuid(), token), CancellationToken.None)).Outcome);

        Assert.EndsWith(token, Assert.Single(apple.Requests).Request.RequestUri!.ToString(), StringComparison.Ordinal);
        var lines = sink.Events.Select(e => e.RenderMessage(CultureInfo.InvariantCulture) + string.Join(' ', e.Properties.Values)).ToList();
        Assert.Contains(lines, l => l.Contains("Sending HTTP request", StringComparison.Ordinal) && l.Contains("/3/device/REDACTED", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task APush_LeavesNoAddressInATrace()
    {
        var asked = new ConcurrentQueue<(string Path, bool Traced)>();
        await using var app = PushServices(asked);
        await app.StartAsync();
        var root = app.Urls.Single();
        var spans = new ConcurrentQueue<string>();
        using (Sdk.CreateTracerProviderBuilder()
            .SetSampler(new AlwaysOnSampler())
            .AddHttpClientInstrumentation()
            .AddProcessor(new SecretUrlTraceProcessor())
            .AddProcessor(new SimpleActivityExportProcessor(new AddressExporter(root, spans)))
            .Build())
        {
            using var http = new HttpClient();
            (await http.PostAsync($"{root}/3/device/{Secret}", null)).EnsureSuccessStatusCode();
            await SendWebPushAsync($"{root}/browser/{Secret}", asked);
        }

        // Both arrived; the first shows that calls are traced here at all, the second has no trace and carries no trace id.
        Assert.Equal([($"/3/device/{Secret}", true), ($"/browser/{Secret}", false)], asked);
        Assert.Equal([$"{root}/3/device/REDACTED"], spans);
    }

    private static async Task SendWebPushAsync(string address, ConcurrentQueue<(string Path, bool Traced)> asked)
    {
        var (server, browser) = (VapidHelper.GenerateVapidKeys(), VapidHelper.GenerateVapidKeys());
        var queue = new PushSendQueue();
        using var sender = new PushSenderBackgroundService(
            new RootDbContextFactory(new DbContextOptions<BlocwerkDbContext>()),
            queue,
            new VapidOptions { Subject = "mailto:push@site.example", PublicKey = server.PublicKey, PrivateKey = server.PrivateKey },
            NullLogger<PushSenderBackgroundService>.Instance);
        await sender.StartAsync(CancellationToken.None);
        queue.TryEnqueue(new PushSendJob(Guid.NewGuid(), address, browser.PublicKey, "AAAAAAAAAAAAAAAAAAAAAA", "{}"));
        for (var i = 0; i < 200 && asked.Count < 2; i++)
        {
            await Task.Delay(50);
        }

        await sender.StopAsync(CancellationToken.None);
    }

    /// <summary>Stands in for Apple and for a browser's push service.</summary>
    private static WebApplication PushServices(ConcurrentQueue<(string Path, bool Traced)> asked)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapPost("/{**path}", (HttpContext http) =>
        {
            asked.Enqueue((http.Request.Path.Value!, http.Request.Headers.ContainsKey("traceparent")));
            return Results.StatusCode(StatusCodes.Status201Created);
        });
        return app;
    }

    private sealed class ListSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    /// <summary>The addresses of the calls to <paramref name="root"/>: other tests make calls of their own meanwhile.</summary>
    private sealed class AddressExporter(string root, ConcurrentQueue<string> addresses) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var span in batch)
            {
                if (span.GetTagItem("url.full")?.ToString() is { } address && address.StartsWith(root, StringComparison.Ordinal))
                {
                    addresses.Enqueue(address);
                }
            }

            return ExportResult.Success;
        }
    }
}
