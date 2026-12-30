// <copyright file="BoulderService.Review.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Signing off a boulder marked for review without editing it.</summary>
public partial class BoulderService
{
    /// <summary>The refusal for a sign-off of a historic or archived boulder: such a boulder is revised, not confirmed.</summary>
    public const string ConfirmNotLiveMessage = "A historic or archived boulder is brought back by revising it, not by confirming it";

    /// <inheritdoc/>
    public async Task ConfirmReviewAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.ConfirmReview");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await using var wallVersion = await WallVersionLock.ShareForBoulderAsync(db, boulderId);
            var boulder = await db.Boulders.Include(b => b.Setters).FirstOrDefaultAsync(b => b.Id == boulderId)
                          ?? throw new InvalidOperationException("Boulder not found");
            if (!await CanManageBoulderAsync(db, boulder, user.Id))
            {
                throw new UserFacingException("Only the creator, a setter, or a wall admin can sign off a boulder");
            }

            // A historic or archived boulder is signed off by revising it onto the current holds, never by a confirm.
            if (boulder.IsHistoric || boulder.IsArchived)
            {
                throw new UserFacingException(ConfirmNotLiveMessage);
            }

            if (!boulder.NeedsReview)
            {
                return;
            }

            // A tracked save, so the change journal records it like any other boulder edit.
            boulder.NeedsReview = false;
            boulder.LostHold = false;
            await db.SaveChangesAsync();
            if (wallVersion is not null)
            {
                await wallVersion.CommitAsync();
            }

            _logger.LogInformation("Boulder {BoulderId} signed off after review", boulderId);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
