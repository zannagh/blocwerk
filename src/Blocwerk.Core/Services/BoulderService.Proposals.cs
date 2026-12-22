// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The grade proposal as screens and apps from before the votes know it: the one grade most climbers disagree with the
/// setters about, answered from the votes (<see cref="GradeVoteService"/>). The table of proposals is no longer written.
/// Only the grade of one lap.
/// </summary>
public partial class BoulderService
{
    /// <summary>The refusal of somebody who may not decide on a grade.</summary>
    public const string GradeDecisionMessage = "Only the boulder's setters can decide on its grade.";

    /// <summary>Who proposed a grade, to everybody but themselves: votes carry no names.</summary>
    public const string AnonymousClimber = "A climber";

    private GradeVoteService Votes => new(_dbContextFactory, _currentUserService, _logger, _pushNotificationService);

    public async Task<GradeProposal> ProposeGradeAsync(Guid boulderId, string proposedGrade)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.ProposeGrade");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await BoulderMemberGuard.EnsureMemberAsync(db, boulderId, user.Id);
            if (await db.Boulders.AnyAsync(b => b.Id == boulderId && b.CreatedByUserId == user.Id))
            {
                throw new InvalidOperationException("Cannot propose a grade for your own boulder");
            }

            // A setter has nobody to ask: the grade changes at once and settles the votes.
            if ((await GradeDeciders.SettersAsync(db, boulderId)).Contains(user.Id))
            {
                await Votes.DecideAsync(boulderId, new GradeDecision(proposedGrade));
                return new GradeProposal { BoulderId = boulderId, ProposedGrade = proposedGrade, ProposedByUserId = user.Id, ProposedBy = user, IsResolved = true };
            }

            var vote = await Votes.CastAsync(boulderId, 1, proposedGrade, seen: null);
            return Shown(vote.Id, boulderId, vote.Grade, vote.UpdatedAt, user);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<GradeProposal?> GetActiveProposalAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetActiveProposal");
        try
        {
            // Only for members, as the votes are: not for visitors, nor on a tablet nobody has picked.
            if (await KioskBylines.UserOrNullAsync(_currentUserService) is not { } user)
            {
                return null;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            var onTheWall = await db.WallMembers.AnyAsync(m => m.UserId == user.Id && db.Boulders.Any(b => b.Id == boulderId && b.WallId == m.WallId));
            var leading = onTheWall ? await LeadingVotesAsync(db, boulderId) : [];
            return leading.Count == 0
                ? null
                : Shown(leading[0].Id, boulderId, leading[0].Grade, leading[0].CreatedAt, leading.Any(v => v.UserId == user.Id) ? user : null);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task AcceptGradeProposalAsync(Guid proposalId, string? expectedGrade = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.AcceptGradeProposal");
        try
        {
            var (vote, leading, _) = await FindProposalAsync(proposalId);
            var grade = leading.Count > 0 ? leading[0].Grade : throw new InvalidOperationException("Proposal not found");
            var current = new GradeDecision(grade, Seen: new GradeSeen(leading[0].SetGrade));
            if (!CountedGradeVote.SameGrade(grade, expectedGrade ?? vote.Grade))
            {
                // Somebody without the right hears that first, not that the proposal changed.
                throw new InvalidOperationException(await CanDecideGradeAsync(vote.BoulderId) ? ProposalChangedMessage : GradeDecisionMessage);
            }

            await Votes.DecideAsync(vote.BoulderId, current);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Keeps the set grade. Somebody who may not decide takes their own vote for that grade back with it, so a wall's only
    /// admin is not stuck with their own proposal when no setter is left.
    /// </summary>
    public async Task RejectGradeProposalAsync(Guid proposalId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.RejectGradeProposal");
        try
        {
            var (vote, leading, user) = await FindProposalAsync(proposalId);
            var ownIsMeant = leading.Any(v => v.UserId == user.Id && CountedGradeVote.SameGrade(v.Grade, vote.Grade));
            if (ownIsMeant && !await CanDecideGradeAsync(vote.BoulderId))
            {
                await Votes.WithdrawAsync(vote.BoulderId, 1);
                return;
            }

            await Votes.DecideAsync(vote.BoulderId, new GradeDecision(MoveTo: null));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> CanDecideGradeAsync(Guid boulderId) =>
        (await Votes.GetAsync(boulderId)).FirstOrDefault() is { CanDecide: true };

    private static async Task<IReadOnlyList<CountedGradeVote>> LeadingVotesAsync(Data.BlocwerkDbContext db, Guid boulderId)
    {
        var votes = (await GradeVoteQuery.CountedAsync(db, [boulderId])).Where(v => v.Lap == 1).ToList();
        return votes.Count == 0 ? [] : new GradeVoteTally(votes[0].SetGrade, votes).Leading();
    }

    private static GradeProposal Shown(Guid id, Guid boulderId, string grade, DateTimeOffset at, User? own)
    {
        var by = own ?? new User { Id = Guid.Empty, Identifier = string.Empty, DisplayName = AnonymousClimber };
        return new GradeProposal { Id = id, BoulderId = boulderId, ProposedGrade = grade, ProposedByUserId = by.Id, ProposedBy = by, CreatedAt = at };
    }

    // The id is that of any vote on the boulder: which grade is meant is what the caller saw, not whose vote gave the id.
    private async Task<(GradeVote Vote, IReadOnlyList<CountedGradeVote> Leading, User User)> FindProposalAsync(Guid proposalId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var vote = await db.GradeVotes.AsNoTracking().FirstOrDefaultAsync(v => v.Id == proposalId && v.Lap == 1)
            ?? throw new InvalidOperationException("Proposal not found");
        return (vote, await LeadingVotesAsync(db, vote.BoulderId), user);
    }
}
