using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Blocwerk.Core.Services;

/// <summary>
/// <see cref="IEmailSender"/> backed by MailKit. Stateless — a fresh <see cref="SmtpClient"/> is
/// created, connected, (optionally) authenticated and disconnected per send, so the sender is safe
/// to register as a singleton.
/// </summary>
public class EmailSender : IEmailSender
{
    /// <summary>The longest one mail may take, connecting included; a silent server holds nobody longer.</summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly SmtpSettings settings;
    private readonly bool staging;
    private readonly ILogger<EmailSender> logger;

    public EmailSender(BlocwerkSettings settings, ILogger<EmailSender> logger)
    {
        this.settings = settings.Smtp;
        staging = settings.Staging;
        this.logger = logger;
    }

    /// <summary>The time one mail may take.</summary>
    internal TimeSpan Timeout { get; init; } = DefaultTimeout;

    public bool IsConfigured => settings.IsConfigured;

    public async Task SendAsync(
        string toEmail,
        string subject,
        string htmlBody,
        string? plainTextBody = null,
        CancellationToken ct = default)
    {
        if (staging)
        {
            // The staging copy sends nothing, not even to a catcher: the address is only an anonymised placeholder there.
            logger.LogInformation("Staging: email to a {Domain} address suppressed, nothing is sent.", RecipientDomain(toEmail));
            return;
        }

        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "SMTP is not configured (SMTP__HOST / SMTP__FROM are empty). Check IsConfigured before sending.");
        }

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName ?? string.Empty, settings.From));
        message.Subject = subject;

        var bodyBuilder = new BodyBuilder { HtmlBody = htmlBody };
        if (!string.IsNullOrWhiteSpace(plainTextBody))
        {
            bodyBuilder.TextBody = plainTextBody;
        }

        message.Body = bodyBuilder.ToMessageBody();

        try
        {
            message.To.Add(MailboxAddress.Parse(toEmail));
            await DeliverAsync(message, ct);
        }
        catch (Exception ex)
        {
            // Neither the address nor the subject goes to the log. The recipient is personal data,
            // and a subject line can carry the payload itself (the verification mail used to put the
            // one-time code there), so a delivery failure would have written both into cleartext logs
            // that ship off the box. The domain is enough to tell a broken relay from a bad address.
            // The exception can repeat the address, so neither the log nor the caller gets it.
            var failure = MailFailure.Describe(ex);
            logger.LogError("Failed to send email to a {Domain} address: {Failure}.", RecipientDomain(toEmail), failure);
            if (ex is TimeoutException or OperationCanceledException)
            {
                throw;
            }

            throw new MailNotSentException(failure);
        }
    }

    private async Task DeliverAsync(MimeMessage message, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, MapSecurity(settings.Security), limit.Token);

            if (!string.IsNullOrWhiteSpace(settings.Username))
            {
                await client.AuthenticateAsync(settings.Username, settings.Password ?? string.Empty, limit.Token);
            }

            await client.SendAsync(message, limit.Token);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"The mail server did not take the mail within {Timeout.TotalSeconds:0.#} seconds.", ex);
        }

        try
        {
            await client.DisconnectAsync(true, limit.Token);
        }
        catch (Exception ex)
        {
            // The server has taken the mail: a goodbye that fails or takes too long does not make it unsent.
            logger.LogDebug("The mail server did not say goodbye: {Failure}.", MailFailure.Describe(ex));
        }
    }

    /// <summary>The domain half of an address, for logging. Never the local part.</summary>
    private static string RecipientDomain(string toEmail)
    {
        var at = toEmail.LastIndexOf('@');
        var domain = at < 0 ? string.Empty : string.Concat(toEmail.Skip(at + 1).TakeWhile(c => char.IsLetterOrDigit(c) || c is '.' or '-'));
        return domain.Length > 0 ? domain : "unknown";
    }

    private static SecureSocketOptions MapSecurity(SmtpSecurity security) => security switch
    {
        SmtpSecurity.StartTls => SecureSocketOptions.StartTls,
        SmtpSecurity.ForceTls => SecureSocketOptions.SslOnConnect,
        SmtpSecurity.Off => SecureSocketOptions.None,
        _ => SecureSocketOptions.StartTls,
    };
}
