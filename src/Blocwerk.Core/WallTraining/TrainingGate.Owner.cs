// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <content>Whose photos a call is about, a visitor without an account included.</content>
public sealed partial class TrainingGate
{
    public const string SignInMessage = "Sign in to use Wall Training.";

    /// <summary>Nobody is signed in, and this is one of Wall Training's own browser routes.</summary>
    public bool IsGuest => visitor?.IsGuest == true;

    /// <summary>Who the call is about, for looking at and removing their own projects.</summary>
    public async Task<TrainingOwner> OwnerAsync(BlocwerkDbContext db, CancellationToken ct = default)
    {
        if (!IsGuest)
        {
            return TrainingOwner.ForUser((await UserAsync(db)).Id);
        }

        EnsurePersonalSession(db);
        var guest = await TrainingGuests.FindAsync(db, visitor!.Secret, ct);
        return guest is null ? TrainingOwner.NothingYet : TrainingOwner.ForGuest(guest.Id);
    }

    /// <summary>The same, allowed to add or change work: for anything that does.</summary>
    public async Task<TrainingOwner> EnabledOwnerAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var owner = await OwnerAsync(db, ct);
        await EnsureEnabledAsync(db, owner, ct);
        return owner;
    }

    /// <summary>The second half of <see cref="EnabledOwnerAsync"/>, for a transaction.</summary>
    public async Task EnsureEnabledAsync(BlocwerkDbContext db, TrainingOwner owner, CancellationToken ct)
    {
        if (!await MayWorkAsync(db, owner, ct))
        {
            throw new UnauthorizedAccessException(owner.IsGuest ? SignInMessage : NotEnabledMessage);
        }

        if (!await HasReadNoticeAsync(db, owner, ct))
        {
            throw new UnauthorizedAccessException(NoticeUnreadMessage);
        }
    }

    /// <summary>Whether Wall Training is on for the owner, the notice aside.</summary>
    public async Task<bool> MayWorkAsync(BlocwerkDbContext db, TrainingOwner owner, CancellationToken ct) =>
        owner.UserId is { } userId
            ? await IsEnabledAsync(db, userId, ct)
            : await GuestsMayAddAsync(db, ct);

    /// <summary>Whether visitors without an account may add photos on this instance now.</summary>
    public async Task<bool> GuestsMayAddAsync(BlocwerkDbContext db, CancellationToken ct) =>
        settings.Training.GuestsMayUpload && await LevelAsync(db, ct) == TrainingAccessLevel.Everybody;

    public async Task<bool> HasReadNoticeAsync(BlocwerkDbContext db, TrainingOwner owner, CancellationToken ct)
    {
        if (owner.UserId is { } userId)
        {
            return await HasReadNoticeAsync(db, userId, ct);
        }

        var guestId = owner.GuestId!.Value;
        return await db.TrainingGuests.AnyAsync(g => g.Id == guestId && g.NoticeVersion == TrainingNotice.Version, ct);
    }
}
