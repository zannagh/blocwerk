// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls.WallPage;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The kiosk consent's read and its writes; what the viewer sees of it is <see cref="WallKioskConsent"/>.
/// </summary>
public partial class WallDetail
{
    private readonly WallKioskConsent kiosk = new();

    // Admins (owner included) and moderators hand over real wall powers, so they get the PIN pre-ticked and a plain
    // warning — but are never blocked from skipping it.
    private bool _kioskIsPrivileged => _isAdmin || _isModerator;

    private async Task LoadKioskConsent()
    {
        try
        {
            kiosk.Consented = await KioskService.HasConsentedAsync(WallId);
        }
        catch (UnauthorizedAccessException)
        {
            kiosk.Consented = false;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Loading the kiosk consent of wall {WallId} failed", WallId);
            kiosk.Consented = false;
        }
    }

    private void OpenKioskDialog() => kiosk.Open(_kioskIsPrivileged);

    private void CloseKioskDialog() => kiosk.Close();

    private async Task SubmitKioskConsent()
    {
        if (kiosk.Busy)
        {
            return;
        }

        string? pin = null;
        if (kiosk.UsePin)
        {
            pin = kiosk.Pin.Trim();
            if (pin.Length is < 4 or > 8 || !pin.All(char.IsAsciiDigit))
            {
                kiosk.DialogError = "The PIN has to be 4 to 8 digits.";
                return;
            }
        }

        kiosk.Busy = true;
        kiosk.DialogError = null;
        try
        {
            await KioskService.ConsentAsync(WallId, pin);
            kiosk.Consented = true;
            kiosk.DialogOpen = false;
            kiosk.Pin = string.Empty;
            await ShowToast(pin == null ? "You're on this wall's kiosk, without a PIN" : "You're on this wall's kiosk");
        }
        catch (UnauthorizedAccessException)
        {
            kiosk.DialogError = "Please sign in again to change your kiosk settings.";
        }
        catch (UserFacingException ex)
        {
            kiosk.DialogError = ex.Message;
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Recording kiosk consent for wall {WallId} failed", WallId);
            kiosk.DialogError = "Your kiosk consent could not be saved. Please try again.";
        }
        finally
        {
            kiosk.Busy = false;
        }
    }

    private async Task RevokeKioskConsent()
    {
        if (kiosk.Busy)
        {
            return;
        }

        kiosk.Busy = true;
        kiosk.Error = null;
        try
        {
            await KioskService.RevokeConsentAsync(WallId);
            kiosk.Consented = false;
            kiosk.ConfirmRevoke = false;
            await ShowToast("You no longer appear on this wall's kiosk");
        }
        catch (UnauthorizedAccessException)
        {
            kiosk.Error = "Please sign in again to change your kiosk settings.";
        }
        catch (Exception ex)
        {
            Serilog.Log.Error(ex, "Revoking kiosk consent for wall {WallId} failed", WallId);
            kiosk.Error = "Your kiosk consent could not be withdrawn. Please try again.";
        }
        finally
        {
            kiosk.Busy = false;
        }
    }
}
