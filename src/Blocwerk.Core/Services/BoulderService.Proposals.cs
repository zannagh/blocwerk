// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The one open grade proposal of a boulder: finding it, and updating it after a lost race.</summary>
public partial class BoulderService
{
    /// <summary>The refusal when a hidden account would replace somebody else's open proposal.</summary>
    public const string ProposalOpenMessage = "A grade proposal is already open on this boulder.";

    // Past the hidden-accounts filter: a boulder holds one open proposal (a unique index), so even one that others
    // cannot see must be found, and is then replaced by theirs.
    private static Task<GradeProposal?> FindOpenProposalAsync(Data.BlocwerkDbContext db, Guid boulderId) =>
        db.GradeProposals
            .IgnoreQueryFilters([Data.BlocwerkDbContext.HiddenAccountsFilter])
            .FirstOrDefaultAsync(gp => gp.BoulderId == boulderId && !gp.IsResolved);

    // A hidden account's proposal counts for nobody, so it never takes another person's away.
    private static void EnsureMayReplace(Data.BlocwerkDbContext db, GradeProposal open, User user)
    {
        if (open.ProposedByUserId != user.Id && db.IsListedAsHidden(user.LoginUsername))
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
        open.ProposedGrade = proposedGrade;
        open.ProposedByUserId = user.Id;
        open.CreatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        _logger.LogInformation("Grade proposal {ProposalId} updated for boulder {BoulderId} by {UserId} after a concurrent create", open.Id, boulderId, user.Id);
        open.ProposedBy = user;
        return open;
    }
}
