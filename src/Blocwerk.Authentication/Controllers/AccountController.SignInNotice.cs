// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.SecondFactor;
using Serilog;

namespace Blocwerk.Authentication.Controllers;

/// <summary>The stop after signing in, when the owner should hear something about their two-factor.</summary>
public partial class AccountController
{
    /// <summary>The page that says it and leads on.</summary>
    public const string SignInNoticePath = "/account/sign-in-notice";

    /// <summary>
    /// Where a finished sign-in goes: to <paramref name="target"/>, by way of the notice when there is one. Not on a wall
    /// tablet, where others read along. The person is signed in by now, so a failure here only leaves the notice out.
    /// </summary>
    private async Task<string> ByWayOfNoticeAsync(Guid? userId, string target)
    {
        if (userId is not { } id || _kioskContext.IsKiosk)
        {
            return target;
        }

        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            var status = await SecondFactorStatus.ReadAsync(db, id);
            return status is not null && (status.NeedsCodes || status.ShowsEvent(DateTimeOffset.UtcNow))
                ? $"{SignInNoticePath}?returnUrl={Uri.EscapeDataString(target)}"
                : target;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "[Web Authentication] The two-factor notice after a sign-in could not be read");
            return target;
        }
    }

    /// <summary>As <see cref="ByWayOfNoticeAsync(Guid?, string)"/>, for the provider identity that just signed in.</summary>
    private async Task<string> ByWayOfNoticeAsync(string provider, string providerUserId, string target)
    {
        Guid? owner = null;
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            owner = (await Services.LegacyIdentityResolver.FindByProviderIdentityAsync(db, provider, providerUserId))?.Id;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "[Web Authentication] The account of a provider sign-in could not be read for its notice");
        }

        return await ByWayOfNoticeAsync(owner, target);
    }
}
