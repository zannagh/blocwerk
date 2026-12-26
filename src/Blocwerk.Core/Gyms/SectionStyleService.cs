// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="ISectionStyleService"/>
/// <param name="contexts">The database.</param>
/// <param name="currentUser">Who asks.</param>
/// <param name="kiosk">Refuses a tablet.</param>
public sealed class SectionStyleService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IKioskContext? kiosk = null) : ISectionStyleService
{
    /// <summary>The refusal of a vote by somebody without a log who did not add the boulder.</summary>
    public const string NeedsLogMessage = "Log this boulder first, then say what it is like.";

    /// <summary>The refusal of more than <see cref="SectionStyleChoice.Most"/>.</summary>
    public const string TooManyMessage = "Three at most. Take one back to say another.";

    /// <summary>The refusal of a vote on a boulder that is archived or taken down.</summary>
    public const string GoneMessage = "This boulder is gone, so there is nothing more to say about it.";

    /// <inheritdoc/>
    public async Task VoteAsync(Guid boulderId, BoulderStyle styles, BoulderHoldType holdTypes, CancellationToken ct = default)
    {
        var choice = new SectionStyleChoice(styles, holdTypes).EnsureKnown();
        if (choice.Count > SectionStyleChoice.Most)
        {
            throw new UserFacingException(TooManyMessage);
        }

        var (db, user) = await OpenAsync(boulderId, ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GradeVoteQuery.LockBoulderAsync(db, boulderId, ct);
        var boulder = await db.Boulders.SingleAsync(b => b.Id == boulderId, ct);
        if (!choice.IsEmpty && (boulder.IsArchived || boulder.TakenDown is not null))
        {
            throw new UserFacingException(GoneMessage);
        }

        var vote = await db.BoulderStyleVotes.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.BoulderId == boulderId && v.UserId == user.Id, ct);
        if (choice.IsEmpty && vote is not null)
        {
            db.BoulderStyleVotes.Remove(vote);
        }
        else if (!choice.IsEmpty)
        {
            if (boulder.CreatedByUserId != user.Id && !await db.Attempts.AnyAsync(a => a.BoulderId == boulderId && a.UserId == user.Id, ct))
            {
                throw new UserFacingException(NeedsLogMessage);
            }

            if (vote is null)
            {
                vote = new BoulderStyleVote { BoulderId = boulderId, UserId = user.Id };
                db.BoulderStyleVotes.Add(vote);
            }

            (vote.Styles, vote.HoldTypes, vote.UpdatedAt) = (styles, holdTypes, DateTimeOffset.UtcNow);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc/>
    public async Task HideAsync(Guid boulderId, BoulderStyle styles, BoulderHoldType holdTypes, CancellationToken ct = default)
    {
        new SectionStyleChoice(styles, holdTypes).EnsureKnown();
        var (db, user) = await OpenAsync(boulderId, ct);
        await using var held = db;
        var boulder = await db.Boulders.SingleAsync(b => b.Id == boulderId, ct);
        var gymId = await db.Walls.Where(w => w.Id == boulder.WallId).Select(w => w.GymId!.Value).SingleAsync(ct);
        if (!await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
        {
            throw new UnauthorizedAccessException(SectionBoulderService.NotAllowed);
        }

        (boulder.HiddenStyles, boulder.HiddenHoldTypes) = (styles, holdTypes);
        await db.SaveChangesAsync(ct);
    }

    // A context with the boulder's section opened to take part there.
    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(Guid boulderId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's sections");
        var user = await currentUser.GetCurrentUserAsync();
        TermsGuard.EnsureAccepted(user, kiosk);
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (await GymClimberAccess.OpenForBoulderAsync(db, boulderId, user.Id, SectionAccess.TakePart, ct))
        {
            return (db, user);
        }

        await db.DisposeAsync();
        throw new UnauthorizedAccessException(SectionBoulderService.NotAllowed);
    }
}
