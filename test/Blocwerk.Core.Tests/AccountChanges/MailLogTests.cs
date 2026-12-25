// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Sockets;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.AppleWeb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>A mail server's answer can repeat the address, so neither the log nor the exception carries it.</summary>
public sealed class MailLogTests : IDisposable
{
    private const string Address = "anna.secret@example.com";

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(30));
    private readonly WallTestHarness h = new();

    public MailLogTests() => listener.Start();

    [Fact]
    public async Task ARefusedRecipient_IsNotNamed()
    {
        var log = new CapturedLog();
        var hashes = Substitute.For<IPasswordService>();
        hashes.Hash(Arg.Any<string>()).Returns("hash");
        var codes = new EmailVerificationService(h.DbContextFactory, hashes, Sender(log.For<EmailSender>()), log.For<EmailVerificationService>());
        var served = RefuseTheRecipientAsync();

        var thrown = await Assert.ThrowsAnyAsync<Exception>(
            () => codes.IssueCodeAsync(EmailVerificationPurpose.Signup, Address, null));
        await served;

        Assert.DoesNotContain("anna.secret", thrown.ToString());
        Assert.All(log.Lines, line => Assert.DoesNotContain("anna.secret", line.Text));
        Assert.Contains(log.Lines, line => line.Text.Contains("Failed to send email to a example.com address: SmtpCommandException RecipientNotAccepted 550"));
        Assert.Contains(log.Lines, line => line.Text.Contains("Failed to send a Signup verification code: MailNotSentException"));
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
        h.Dispose();
    }

    private EmailSender Sender(ILogger<EmailSender> log)
    {
        var settings = new BlocwerkSettings(new ConfigurationBuilder().Build());
        settings.Smtp.Host = "127.0.0.1";
        settings.Smtp.Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        settings.Smtp.From = "wall@example.com";
        settings.Smtp.Username = null;
        settings.Smtp.Security = SmtpSecurity.Off;
        return new EmailSender(settings, log);
    }

    private async Task RefuseTheRecipientAsync()
    {
        using var client = await listener.AcceptTcpClientAsync(stop.Token);
        using var reader = new StreamReader(client.GetStream());
        await using var writer = new StreamWriter(client.GetStream()) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 test");
        while (await reader.ReadLineAsync(stop.Token) is { } line)
        {
            var refused = line.StartsWith("RCPT", StringComparison.OrdinalIgnoreCase);
            await writer.WriteLineAsync(refused ? $"550 5.1.1 <{Address}>: no such user" : "250 ok");
            if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }
    }
}
