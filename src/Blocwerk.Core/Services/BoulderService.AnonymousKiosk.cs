// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    /// <inheritdoc />
    public async Task<bool> CanCreateAnonymouslyAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        return await KioskAnonymousSetting.IsAllowedAsync(db, _kioskContext, _kioskKeyValidator, wallId, ct);
    }

    /// <summary>
    /// The gate on the app's ONE unauthenticated write. Throws unless every condition in
    /// <see cref="KioskAnonymousSetting"/> holds AND the tablet is inside its volume budget.
    /// </summary>
    /// <remarks>
    /// Note what is NOT read here: <paramref name="wallId"/> is only ever COMPARED against the wall
    /// in the protected device cookie, never trusted from the caller. A form or route naming another
    /// wall fails the comparison and is refused, so there is no way to aim an anonymous write at a
    /// wall the tablet is not bolted to.
    /// </remarks>
    /// <exception cref="UnauthorizedAccessException">This session may not create anonymously.</exception>
    private async Task EnsureAnonymousKioskCreateAllowedAsync(BlocwerkDbContext db, Guid wallId)
    {
        if (!await KioskAnonymousSetting.IsAllowedAsync(db, _kioskContext, _kioskKeyValidator, wallId))
        {
            // Deliberately the same exception an ordinary signed-out caller already got from
            // GetCurrentUserAsync, so nothing downstream has to learn a new failure mode and the
            // page above keeps sending them to sign in.
            throw new UnauthorizedAccessException(
                "Creating a boulder requires a signed-in user, or a kiosk tablet on a wall that allows it");
        }

        // The tablet is entitled; is it inside its budget? Missing throttle fails closed — an
        // unattended write surface with no cap is not something to default into.
        var apiKeyId = _kioskContext?.KioskApiKeyId ?? Guid.Empty;
        if (_kioskThrottle is null)
        {
            _logger.LogWarning(
                "Anonymous kiosk create refused on wall {WallId} with key {ApiKeyId}: no volume throttle is wired",
                wallId, apiKeyId);
            throw new KioskSettingRefusedException(
                "This tablet has created too many boulders recently. Sign in to keep setting.");
        }

        // CHECK only — the create is counted in RecordAnonymousKioskCreate once it has actually
        // landed, so a refused or failed write does not spend the tablet's or the wall's budget.
        // Checking here rather than only at the end still means a caller that is already at its cap
        // is turned away before any work is done.
        var budget = _kioskThrottle.Check(apiKeyId, wallId, DateTimeOffset.UtcNow);
        if (budget == KioskAnonymousSettingBudget.InstallationCapReached)
        {
            // Not routine throttling: the installation-wide backstop sits far above real load, so
            // reaching it is an incident. Logged at Error, and distinctly, so it is findable.
            _logger.LogError(
                "Anonymous kiosk create refused on wall {WallId} with key {ApiKeyId}: the INSTALLATION-WIDE "
                + "anonymous setting backstop of {MaxGlobal} per {Window} tripped — this is not ordinary load",
                wallId, apiKeyId, KioskAnonymousSettingThrottle.MaxGlobal, KioskAnonymousSettingThrottle.Window);
            throw new KioskSettingRefusedException(
                "Anonymous setting is temporarily unavailable. Sign in to keep setting.");
        }

        if (budget != KioskAnonymousSettingBudget.Allowed)
        {
            _logger.LogWarning(
                "Anonymous kiosk create refused on wall {WallId} with key {ApiKeyId}: {Budget}",
                wallId, apiKeyId, budget);
            throw new KioskSettingRefusedException(
                "This tablet has created too many boulders recently. Sign in to keep setting.");
        }
    }

    /// <summary>
    /// Counts one anonymous kiosk create that actually reached the database. Separate from the gate
    /// above on purpose: budget is spent by writes that happened, not by attempts.
    /// </summary>
    private void RecordAnonymousKioskCreate(Guid wallId)
    {
        _kioskThrottle?.Record(_kioskContext?.KioskApiKeyId ?? Guid.Empty, wallId, DateTimeOffset.UtcNow);
    }
}
