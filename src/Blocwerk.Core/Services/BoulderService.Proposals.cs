// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The one open grade proposal of a boulder: finding it, updating it after a lost race, and who decides on it.</summary>
public partial class BoulderService
{
    /// <summary>The refusal when a hidden account would replace somebody else's open proposal.</summary>
    public const string ProposalOpenMessage = "A grade proposal is already open on this boulder.";

    /// <summary>The refusal of somebody who may not accept or reject a grade proposal.</summary>
    public const string GradeDecisionMessage = "Only the boulder's setters can decide on its grade.";

    public async Task<bool> CanDecideGradeAsync(Guid boulderId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var boulder = await db.Boulders.AsNoTracking().Where(b => b.Id == boulderId).Select(b => new { b.WallId }).FirstOrDefaultAsync();
        if (boulder is null)
        {
            return false;
        }

        var proposer = await db.GradeProposals.Where(p => p.BoulderId == boulderId && !p.IsResolved)
            .Select(p => (Guid?)p.ProposedByUserId).FirstOrDefaultAsync();
        return await GradeDeciders.MayDecideAsync(db, boulder.WallId, boulderId, user.Id, proposer);
    }

    private async Task EnsureMayDecideAsync(Data.BlocwerkDbContext db, GradeProposal proposal, User user)
    {
        if (!await GradeDeciders.MayDecideAsync(db, proposal.Boulder.WallId, proposal.BoulderId, user.Id, proposal.ProposedByUserId))
        {
            _logger.LogWarning("Grade decision denied: user {UserId}, boulder {BoulderId}, proposal {ProposalId}", user.Id, proposal.BoulderId, proposal.Id);
            throw new InvalidOperationException(GradeDecisionMessage);
        }
    }

    // A setter has nobody to ask: the grade changes at once. It is kept as a resolved proposal, and settles an open one.
    private async Task<GradeProposal> ChangeGradeAsSetterAsync(Data.BlocwerkDbContext db, Boulder boulder, string grade, User user)
    {
        if (await FindOpenProposalAsync(db, boulder.Id) is { } open)
        {
            EnsureMayReplace(db, open, user);
            open.IsResolved = true;
        }

        var change = new GradeProposal { BoulderId = boulder.Id, ProposedByUserId = user.Id, ProposedGrade = grade, IsResolved = true };
        db.GradeProposals.Add(change);
        boulder.Grade = grade;
        await db.SaveChangesAsync();
        _logger.LogInformation("Grade of boulder {BoulderId} changed by its setter {UserId}", boulder.Id, user.Id);
        change.ProposedBy = user;
        return change;
    }

    // Told once per opinion: sending the same grade again says nothing new.
    private async Task AnnounceProposalAsync(GradeProposal proposal, (Guid UserId, string Grade)? before)
    {
        if (_pushNotificationService is not null && before != (proposal.ProposedByUserId, proposal.ProposedGrade))
        {
            await _pushNotificationService.NotifyGradeProposalAsync(proposal.BoulderId, proposal.ProposedByUserId, proposal.ProposedGrade);
        }
    }

    // Past the hidden-accounts filter: a boulder holds one open proposal (a unique index), so even one that others
    // cannot see must be found, and is then replaced by theirs.
    private static Task<GradeProposal?> FindOpenProposalAsync(Data.BlocwerkDbContext db, Guid boulderId) =>
        db.GradeProposals
            .IgnoreQueryFilters([Data.BlocwerkDbContext.HiddenAccountsFilter])
            .FirstOrDefaultAsync(gp => gp.BoulderId == boulderId && !gp.IsResolved);

    // A hidden account's proposal counts for nobody, so it never takes another person's away.
    private static void EnsureMayReplace(Data.BlocwerkDbContext db, GradeProposal open, User user)
    {
        if (open.ProposedByUserId != user.Id && db.IsListedAsHidden(user.Id))
        {
            throw new UserFacingException(ProposalOpenMessage);
        }
    }

    /// <summary>Updates the boulder's one open proposal to <paramref name="proposedGrade"/> by <paramref name="user"/>.</summary>
    private async Task<GradeProposal> UpdateOpenProposalAsync(Guid boulderId, string proposedGrade, User user)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var open = await FindOpenProposalAsync(db, boulderId)
                   ?? throw new InvalidOperationException("Proposal not found");
        EnsureMayReplace(db, open, user);
        var before = (open.ProposedByUserId, open.ProposedGrade);
        open.ProposedGrade = proposedGrade;
        open.ProposedByUserId = user.Id;
        open.CreatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        _logger.LogInformation("Grade proposal {ProposalId} updated for boulder {BoulderId} by {UserId} after a concurrent create", open.Id, boulderId, user.Id);
        open.ProposedBy = user;
        await AnnounceProposalAsync(open, before);
        return open;
    }
}
