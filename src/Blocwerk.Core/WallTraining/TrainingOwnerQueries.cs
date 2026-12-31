// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The one place that says which projects are an owner's. Every owner query goes through it: a comparison with a
/// missing id would match the projects nobody owns any more.
/// </summary>
public static class TrainingOwnerQueries
{
    public static IQueryable<TrainingProject> OwnedBy(this IQueryable<TrainingProject> projects, TrainingOwner owner)
    {
        if (owner.GuestId is { } guestId)
        {
            return projects.Where(p => p.OwnerGuestId == guestId);
        }

        var userId = owner.UserId!.Value;
        return projects.Where(p => p.OwnerUserId == userId);
    }
}
