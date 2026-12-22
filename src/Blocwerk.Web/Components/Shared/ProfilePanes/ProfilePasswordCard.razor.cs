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
            var status = await FirstPassword.SendCodeAsync();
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
        try
        {
            // The services check the username and the current password or the code; their refusals surface here as
            // InvalidOperationException.
            OwnSignOut.Begin();
            stored = NeedsCode
                ? await FirstPassword.SetAsync(username, password, mailCode)
                : await CurrentUserService.SetPasswordAsync(username, password, Target.HasPassword ? current : null);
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
            await StaySignedInAsync(moment);
            return;
        }

        OwnSignOut.GiveUp();
        busy = false;
    }

    // The new password ended this browser's session too. Only a request can write a new cookie, so the page is loaded again.
    private async Task StaySignedInAsync(DateTimeOffset ended)
    {
        var principal = (await Authentication.GetAuthenticationStateAsync()).User;
        Navigation.NavigateTo(SessionRenewal.PathFor(principal, Target.Id, ended), forceLoad: true);
    }
}
