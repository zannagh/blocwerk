// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>State and handlers of the two-factor card. The new codes are a field of the open page and nowhere else.</summary>
public partial class ProfileTwoFactorCard
{
    /// <summary>The card's anchor, for links that should open it.</summary>
    public const string Anchor = "two-factor";

    private SecondFactorStatus? status;
    private TotpEnrollment? enrollment;
    private IReadOnlyList<string>? codes;
    private Panel panel;
    private string code = string.Empty;
    private string password = string.Empty;
    private bool busy;
    private bool opened;
    private string? error;

    [Inject]
    private ILogger<ProfileTwoFactorCard> Logger { get; set; } = null!;

    private enum Panel
    {
        None,
        NewCodes,
        LostPhone,
    }

    /// <summary>The account being edited, always the signed-in viewer.</summary>
    [Parameter]
    [EditorRequired]
    public User Target { get; set; } = default!;

    /// <summary>Raised after a save, so the page loads the viewer again. The card stays, and with it the codes.</summary>
    [Parameter]
    public EventCallback OnSelfChanged { get; set; }

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = default!;

    [Inject]
    private RecoveryCodeService RecoveryCodes { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string Title => !Target.HasTotp ? "Two-factor authentication"
        : status is { NeedsCodes: true } && codes == null ? "Two-factor authentication (make recovery codes)"
        : "Two-factor authentication (all set)";

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        await LoadStatusAsync();

        // Open for whoever follows a link to it, and while it has something to say.
        opened = Navigation.Uri.EndsWith($"#{Anchor}", StringComparison.Ordinal)
            || (status is not null && (status.NeedsCodes || status.ShowsEvent(DateTimeOffset.UtcNow)));
    }

    private async Task LoadStatusAsync()
    {
        try
        {
            status = await RecoveryCodes.StatusAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The state of an account's second factor could not be read");
            status = null;
        }
    }

    private void Show(Panel which)
    {
        panel = which;
        code = string.Empty;
        password = string.Empty;
        error = null;
    }

    // The field is empty after every try, a refused one too: the page may stay open on a shared desk.
    private string TakePassword()
    {
        var typed = password;
        password = string.Empty;
        return typed;
    }

    private void CancelEnrollment()
    {
        enrollment = null;
        Show(Panel.None);
    }

    private Task EnableAsync() => RunAsync("Couldn't start two-factor setup. Please try again.", async () =>
    {
        enrollment = await CurrentUser.BeginTotpEnrollmentAsync(TakePassword());
        code = string.Empty;
    });

    private Task ConfirmAsync() => RunAsync("Couldn't verify that code. Please try again.", async () =>
    {
        if (await CurrentUser.ConfirmTotpAsync(code) is not { } made)
        {
            error = "That code didn't match. Check your app's time and try again.";
            return;
        }

        enrollment = null;
        await ShowNewAsync(made);
    });

    private Task MakeCodesAsync() => RunAsync("Couldn't make new codes. Please try again.", async () =>
    {
        // Said here, not by the server: an empty field would count as a wrong try.
        if (password.Length == 0 || string.IsNullOrWhiteSpace(code))
        {
            error = password.Length == 0 ? "Enter your password too." : "Enter the code from your authenticator too.";
            return;
        }

        if (await RecoveryCodes.MakeAsync(TakePassword(), code) is not { } made)
        {
            error = $"That didn't match. Check your password and the code and try again. {WrongTryLimit.Sentence}";
            return;
        }

        await ShowNewAsync(made);
    });

    private Task DisableAsync() => RunAsync("Couldn't disable two-factor. Please try again.", async () =>
    {
        // Said here, not by the server: a missing password would count as a wrong try.
        if (RecoveryCodeFormat.Read(code) is not null && password.Length == 0)
        {
            error = "Enter your password too.";
            return;
        }

        if (!await CurrentUser.DisableTotpAsync(code, TakePassword()))
        {
            error = panel == Panel.LostPhone
                ? $"That didn't match. Check the recovery code and your password and try again. {WrongTryLimit.Sentence}"
                : $"That code didn't match. Check your app's time and try again. {WrongTryLimit.Sentence}";
            return;
        }

        codes = null;
        await ReloadAsync();
    });

    private async Task ShowNewAsync(IReadOnlyList<string> made)
    {
        codes = made;
        await ReloadAsync();
    }

    private async Task ReloadAsync()
    {
        Show(Panel.None);
        CurrentUser.InvalidateCache();
        await OnSelfChanged.InvokeAsync();
        await LoadStatusAsync();
    }

    private async Task RunAsync(string failed, Func<Task> work)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        error = null;
        try
        {
            await work();
        }
        catch (TotpAlreadyOnException ex)
        {
            // Switched on in another tab meanwhile: this page shows it as it is now.
            enrollment = null;
            await ReloadAsync();
            error = ex.Message;
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Sentence(ex, Logger, failed);
        }
        finally
        {
            busy = false;
        }
    }
}
