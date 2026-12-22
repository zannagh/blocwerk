// <copyright file="ProfileAccountPane.razor.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>
/// State and handlers behind the account pane: TOTP enrolment
/// and OAuth account linking. Lifted verbatim out of the single-file profile page.
/// </summary>
public partial class ProfileAccountPane
{
    /// <summary>The account being edited — always the signed-in viewer.</summary>
    [Parameter]
    [EditorRequired]
    public User Target { get; set; } = default!;

    /// <summary>Raised after a save so the page reloads the viewer and re-renders every pane.</summary>
    [Parameter]
    public EventCallback OnSelfChanged { get; set; }

    /// <summary>Provider keys already linked to this account.</summary>
    [Parameter]
    public IReadOnlyList<string> LinkedProviders { get; set; } = [];

    /// <summary>Every provider enabled on this installation, in display order.</summary>
    [Parameter]
    public IReadOnlyList<(string Key, string Label)> AllProviders { get; set; } = [];

    /// <summary>Result text for a just-completed link round trip, or null.</summary>
    [Parameter]
    public string? LinkMessage { get; set; }

    /// <summary>Whether the page was just loaded again after a new password was stored.</summary>
    [Parameter]
    public bool PasswordSaved { get; set; }

    private TotpEnrollment? totpEnrollment;
    private string totpCode = string.Empty;
    private string totpPassword = string.Empty;
    private bool totpBusy;
    private string? totpError;

    // Case-insensitive so a provider key ("github") still matches a stored identity regardless of casing.
    private bool IsProviderLinked(string providerKey) =>
        LinkedProviders.Any(p => string.Equals(p, providerKey, StringComparison.OrdinalIgnoreCase));

    private async Task EnableTotpAsync()
    {
        totpBusy = true;
        totpError = null;
        try
        {
            var password = totpPassword;
            totpPassword = string.Empty;
            totpEnrollment = await CurrentUserService.BeginTotpEnrollmentAsync(password);
            totpCode = string.Empty;
        }
        catch (TotpAlreadyOnException ex)
        {
            // Switched on in another tab meanwhile: this page shows it as it is now.
            totpEnrollment = null;
            totpCode = string.Empty;
            totpError = ex.Message;
            await OnSelfChanged.InvokeAsync();
        }
        catch (InvalidOperationException ex)
        {
            totpError = ex.Message;
        }
        catch (Exception)
        {
            totpError = "Couldn't start two-factor setup. Please try again.";
        }
        finally
        {
            totpBusy = false;
        }
    }

    private async Task ConfirmTotpAsync()
    {
        totpBusy = true;
        totpError = null;
        try
        {
            var ok = await CurrentUserService.ConfirmTotpAsync(totpCode);
            if (ok)
            {
                totpEnrollment = null;
                totpCode = string.Empty;
                CurrentUserService.InvalidateCache();
                await OnSelfChanged.InvokeAsync();
            }
            else
            {
                totpError = "That code didn't match. Check your app's time and try again.";
            }
        }
        catch (TotpAlreadyOnException ex)
        {
            // Switched on in another tab meanwhile: this page shows it as it is now.
            totpEnrollment = null;
            totpCode = string.Empty;
            totpError = ex.Message;
            await OnSelfChanged.InvokeAsync();
        }
        catch (ApiKeySessionRestrictedException ex)
        {
            totpError = ex.Message;
        }
        catch (Exception)
        {
            totpError = "Couldn't verify that code. Please try again.";
        }
        finally
        {
            totpBusy = false;
        }
    }

    private void CancelTotpEnrollment()
    {
        totpEnrollment = null;
        totpCode = string.Empty;
        totpError = null;
    }

    private async Task DisableTotpAsync()
    {
        totpBusy = true;
        totpError = null;
        try
        {
            // Step-up: a current authenticator code is required to disable 2FA.
            var ok = await CurrentUserService.DisableTotpAsync(totpCode);
            if (ok)
            {
                totpEnrollment = null;
                totpCode = string.Empty;
                CurrentUserService.InvalidateCache();
                await OnSelfChanged.InvokeAsync();
            }
            else
            {
                totpError = "That code didn't match. Check your app's time and try again.";
            }
        }
        catch (UserFacingException ex)
        {
            totpError = ex.Message;
        }
        catch (Exception)
        {
            totpError = "Couldn't disable two-factor. Please try again.";
        }
        finally
        {
            totpBusy = false;
        }
    }
}
