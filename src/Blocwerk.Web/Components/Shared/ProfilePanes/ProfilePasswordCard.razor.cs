// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>State and handlers behind the password card.</summary>
public partial class ProfilePasswordCard
{
    private string username = string.Empty;
    private string current = string.Empty;
    private string password = string.Empty;
    private string confirm = string.Empty;
    private string mailCode = string.Empty;
    private string totpCode = string.Empty;
    private string? error;
    private string? info;
    private bool busy;
    private bool opened;

    /// <summary>The account being edited: always the signed-in person.</summary>
    [Parameter]
    [EditorRequired]
    public User Target { get; set; } = default!;

    /// <summary>Whether the page was just loaded again after a new password was stored.</summary>
    [Parameter]
    public bool Saved { get; set; }

    private bool NeedsCode => OwnerProofRule.For(Target) == OwnerProof.MailedCode;

    private async Task SendCodeAsync()
    {
        (busy, opened, error, info) = (true, true, null, null);
        try
        {
            var status = await OwnPassword.SendCodeAsync();
            info = status == EmailVerificationStatus.Success ? "We sent you a 6-digit code. It expires in 10 minutes." : null;
            error = status switch
            {
                EmailVerificationStatus.Success => null,
                EmailVerificationStatus.Throttled => "You requested a code very recently. Please wait a few minutes and try again.",
                _ => "We couldn't send the code. Please try again.",
            };
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
        }
        catch (Exception)
        {
            error = "We couldn't send the code. Please try again.";
        }

        busy = false;
    }

    private async Task SaveAsync()
    {
        // A second click before the button is off: its failure would take back what the first one announced.
        if (busy)
        {
            return;
        }

        (opened, info) = (true, null);
        error = password.Length < 8 ? "Password must be at least 8 characters."
            : password != confirm ? "The passwords don't match."
            : null;
        if (error != null)
        {
            return;
        }

        busy = true;
        DateTimeOffset? stored = null;
        var session = (await Authentication.GetAuthenticationStateAsync()).User;
        var announcement = SessionRenewal.Announce(session);
        try
        {
            // The service checks the username and who the person is; its refusals surface here as InvalidOperationException.
            OwnSignOut.Begin();
            stored = await OwnPassword.SetAsync(username, password, current, NeedsCode ? mailCode : totpCode);
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
        }
        catch (Exception)
        {
            error = "Couldn't save your password. Please try again.";
        }

        if (stored is { } moment)
        {
            // The new password ended this browser's session too. Only a request can write a new cookie, so the page is loaded again.
            Navigation.NavigateTo(SessionRenewal.PathFor(session, Target.Id, moment), forceLoad: true);
            return;
        }

        SessionRenewal.Withdraw(session, announcement);
        OwnSignOut.GiveUp();
        busy = false;
    }
}
