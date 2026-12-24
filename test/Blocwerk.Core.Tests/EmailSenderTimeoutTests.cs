// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A mail server that stops answering holds a sender for its own limit only, and a mail it took counts as sent.</summary>
public sealed class EmailSenderTimeoutTests : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();

    public EmailSenderTimeoutTests() => listener.Start();

    [Fact]
    public void TheLimitIsTenSeconds() => Assert.Equal(TimeSpan.FromSeconds(10), EmailSender.DefaultTimeout);

    [Fact]
    public async Task AServerThatNeverSpeaks_IsGivenUp()
    {
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutException>(() => SendAsync(TimeSpan.FromMilliseconds(300)));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"took {watch.Elapsed}");
    }

    [Fact]
    public async Task ACallerWhoGivesUp_IsNoTimeout()
    {
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SendAsync(TimeSpan.FromSeconds(8), caller.Token));
    }

    [Fact]
    public async Task AMailTheServerTook_IsSent_EvenWithoutAGoodbye()
    {
        var served = ServeWithoutGoodbyeAsync();

        await SendAsync(TimeSpan.FromSeconds(2));

        Assert.True(await served);
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
    }

    private Task SendAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var settings = new BlocwerkSettings(new ConfigurationBuilder().Build());
        settings.Smtp.Host = "127.0.0.1";
        settings.Smtp.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        settings.Smtp.From = "wall@example.com";
        settings.Smtp.Username = null;
        settings.Smtp.Security = SmtpSecurity.Off;
        return new EmailSender(settings, NullLogger<EmailSender>.Instance) { Timeout = timeout }
            .SendAsync("anna@example.com", "Hello", "<p>Hello</p>", ct: ct);
    }

    // Takes one mail and then says nothing to QUIT. True once the mail was taken and the sender has left.
    private async Task<bool> ServeWithoutGoodbyeAsync()
    {
        using var client = await listener.AcceptTcpClientAsync(stop.Token);
        using var reader = new StreamReader(client.GetStream());
        await using var writer = new StreamWriter(client.GetStream()) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 test");
        var taken = false;
        var inData = false;
        while (await reader.ReadLineAsync(stop.Token) is { } line)
        {
            if (inData)
            {
                if (line == ".")
                {
                    (inData, taken) = (false, true);
                    await writer.WriteLineAsync("250 taken");
                }
            }
            else if (!line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                inData = line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase);
                await writer.WriteLineAsync(inData ? "354 go on" : "250 ok");
            }
        }

        return taken;
    }
}
