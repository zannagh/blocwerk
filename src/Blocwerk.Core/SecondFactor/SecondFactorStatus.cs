// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.SecondFactor;

/// <summary>What an account's owner should hear about their two-factor, on the profile and after signing in.</summary>
/// <param name="On">Whether two-factor is on.</param>
/// <param name="CodesLeft">How many recovery codes still work.</param>
/// <param name="Event">What last happened, if anything did.</param>
/// <param name="EventAt">When.</param>
public sealed record SecondFactorStatus(bool On, int CodesLeft, SecondFactorEvent? Event, DateTimeOffset? EventAt)
{
    /// <summary>From this many codes on it is time for new ones.</summary>
    public const int FewCodes = 3;

    /// <summary>How long an event is shown, whoever has seen it: the first to see it may be the stranger who caused it.</summary>
    public static readonly TimeSpan ShownFor = TimeSpan.FromDays(30);

    /// <summary>Gets a value indicating whether the owner should make new codes.</summary>
    public bool NeedsCodes => On && CodesLeft <= FewCodes;

    /// <summary>Gets how many codes are left, as a sentence.</summary>
    public string CodesSentence => CodesLeft switch
    {
        0 => "You have no recovery codes yet.",
        1 => "1 recovery code is left. It signs you in only if two-factor goes off as well.",
        _ => $"{CodesLeft} of {RecoveryCodeFormat.Count} recovery codes left.",
    };

    /// <summary>Gets why to make codes when <see cref="NeedsCodes"/> says so.</summary>
    public string Reminder => $"Make {(CodesLeft == 0 ? "ten" : "new ones")}, so a lost phone doesn't lock you out.";

    /// <summary>Gets what happened, as a sentence.</summary>
    public string? Happened => Event switch
    {
        SecondFactorEvent.RecoveryCodeUsed => "A recovery code was used to sign in.",
        SecondFactorEvent.SwitchedOff => "Two-factor was switched off.",
        SecondFactorEvent.SwitchedOffAtSignIn => "A recovery code was used to sign in, and two-factor was switched off in the same step.",
        SecondFactorEvent.NewCodes => "New recovery codes were made. The old ones no longer work.",
        SecondFactorEvent.SwitchedOn => "Two-factor was switched on.",
        _ => null,
    };

    /// <summary>Gets what to do if it was somebody else. With two-factor on, the authenticator may be the stranger's.</summary>
    public string Advice => (On, Event) switch
    {
        (false, _) => "That wasn't you? Set a new password, sign out everywhere and switch two-factor on again.",
        (true, SecondFactorEvent.SwitchedOn) =>
            $"That wasn't you? Set a new password, sign out everywhere and write to {BlocwerkContact.Email}, so we can switch it off.",
        _ => "That wasn't you? Set a new password, make new recovery codes and sign out everywhere. "
            + $"If your authenticator's codes don't work, write to {BlocwerkContact.Email}.",
    };

    /// <summary>Gets a value indicating whether somebody signed in with a recovery code, so the phone may be lost.</summary>
    public bool PhoneMayBeLost => Event is SecondFactorEvent.RecoveryCodeUsed or SecondFactorEvent.SwitchedOffAtSignIn;

    /// <summary>Reads the status of an account.</summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <returns>The status, or null when the account is gone.</returns>
    public static Task<SecondFactorStatus?> ReadAsync(BlocwerkDbContext db, Guid userId) =>
        db.Users.AsNoTracking().Where(u => u.Id == userId && u.DeletedAt == null)
            .Select(u => new SecondFactorStatus(
                u.TotpEnabled, db.RecoveryCodes.Count(c => c.UserId == u.Id), u.SecondFactorEvent, u.SecondFactorEventAt))
            .FirstOrDefaultAsync();

    /// <summary>Whether the event is still shown.</summary>
    /// <param name="now">The time.</param>
    /// <returns>True for 30 days.</returns>
    public bool ShowsEvent(DateTimeOffset now) => Happened is not null && EventAt is { } at && now - at < ShownFor;
}
