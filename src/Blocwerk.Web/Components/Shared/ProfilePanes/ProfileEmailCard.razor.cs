// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>The e-mail card: what <see cref="RecoveryEmailService"/> asks for and answers, in words.</summary>
public partial class ProfileEmailCard
{
    private string address = string.Empty;
    private string password = string.Empty;
    private string totpCode = string.Empty;
    private string mailCode = string.Empty;
    private string? sentTo;
    private string? error;
    private string? info;
    private bool busy;
    private bool opened;
    private OwnerProof needed;
    private bool proofKnown;

    // The page hands in a new User after every reload. Only then is the address filled in, so that a render from elsewhere
    // never overwrites what is being typed.
    private User? syncedFor;

    /// <summary>The account being edited: always the signed-in person.</summary>
    [Parameter]
    [EditorRequired]
    public User Target { get; set; } = default!;

    /// <summary>Raised after the address was stored, so the page reloads the person.</summary>
    [Parameter]
    public EventCallback OnSaved { get; set; }

    [Inject]
    private RecoveryEmailService RecoveryEmail { get; set; } = default!;

    [Inject]
    private ILogger<ProfileEmailCard> Logger { get; set; } = default!;

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(syncedFor, Target))
        {
            return;
        }

        // A confirmed address is not filled in: the field is for the new one.
        syncedFor = Target;
        address = Target.EmailVerified ? string.Empty : Target.Email ?? string.Empty;
        needed = await RecoveryEmail.NeededProofAsync();
        proofKnown = true;
    }

    private string Sentence(RecoveryEmailResult result) => result switch
    {
        RecoveryEmailResult.Expired => "That code has expired. Request a new one.",
        RecoveryEmailResult.TooManyAttempts => EmailVerificationService.TriesUsedUp,
        RecoveryEmailResult.Throttled => "You requested a code very recently. Please wait a few minutes and try again.",
        RecoveryEmailResult.TooManyFromNetwork => "Too many codes were requested from your network. Please wait a few minutes and try again.",
        RecoveryEmailResult.NotConfigured => "Email sending isn't configured on this server.",
        RecoveryEmailResult.AddressTaken => "That email is already in use by another account.",
        RecoveryEmailResult.NotProven => $"That didn't match. Check your password{(Target.HasTotp ? " and code" : string.Empty)}. {WrongTryLimit.Sentence}",
        RecoveryEmailResult.PasswordFirst => "Please set a password first, under \"Password sign-in\" on this page.",
        RecoveryEmailResult.Unchanged => "That is your confirmed address already. Enter the new one.",
        _ => "That code didn't match. Check it and try again.",
    };

    private Task SendAsync() => RunAsync(async () =>
    {
        var (to, asked) = (address, needed == OwnerProof.Password);
        var result = await RecoveryEmail.StartAsync(to, password, totpCode);
        (password, totpCode) = (string.Empty, string.Empty);
        needed = await RecoveryEmail.NeededProofAsync();
        if (result == RecoveryEmailResult.CodeSent)
        {
            (sentTo, mailCode) = (to.Trim(), string.Empty);
            info = $"We sent a 6-digit code to {sentTo}. It expires in 10 minutes.";
            return;
        }

        error = result switch
        {
            RecoveryEmailResult.ProofMissing when !asked => "That took too long. Please show again that it is you.",
            RecoveryEmailResult.ProofMissing when Target.HasTotp => "Please enter your password and the code from your authenticator.",
            RecoveryEmailResult.ProofMissing => "Please enter your password.",
            RecoveryEmailResult.WrongCode => "That doesn't look like a valid email address.",
            _ => Sentence(result),
        };
    });

    private Task ConfirmAsync() => RunAsync(async () =>
    {
        var result = await RecoveryEmail.ConfirmAsync(mailCode);
        if (result != RecoveryEmailResult.WrongCode)
        {
            sentTo = null;
        }

        if (result != RecoveryEmailResult.Saved)
        {
            error = Sentence(result);
            return;
        }

        await OnSaved.InvokeAsync();
        needed = await RecoveryEmail.NeededProofAsync();
        info = "Your email is verified.";
    });

    private async Task RunAsync(Func<Task> step)
    {
        (busy, error, info, opened) = (true, null, null, true);
        try
        {
            await step();
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Sentence(ex, Logger, "That didn't work. Please try again.");
        }
        finally
        {
            busy = false;
        }
    }
}
