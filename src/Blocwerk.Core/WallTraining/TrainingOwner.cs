// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>Whose photos a call is about: a signed-in person's, or a visitor's without an account. Never neither.</summary>
public sealed record TrainingOwner
{
    private TrainingOwner(Guid? userId, Guid? guestId) => (UserId, GuestId) = (userId, guestId);

    /// <summary>A visitor who has not uploaded anything: they own nothing.</summary>
    public static TrainingOwner NothingYet { get; } = new(null, Guid.Empty);

    public Guid? UserId { get; }

    public Guid? GuestId { get; }

    public bool IsGuest => GuestId is not null;

    /// <summary>The user's or the guest's id.</summary>
    public Guid Id => UserId ?? GuestId!.Value;

    public static TrainingOwner ForUser(Guid userId) => new(userId, null);

    public static TrainingOwner ForGuest(Guid guestId) => new(null, guestId);
}
