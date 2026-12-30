// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    public async Task<Boulder> ReviseBoulderAsync(
        Guid boulderId,
        List<BoulderHoldInput>? updatedHolds,
        string? name = null,
        string? grade = null,
        bool? kickboardFootholdsOn = null,
        bool? handsFollowFeet = null,
        string? footColorOnly = null,
        bool noMatch = false,
        IReadOnlyList<Guid>? setterUserIds = null,
        string? customRule = null,
        BoulderStyle? styles = null,
        BoulderHoldTypeChange? holdType = null,
        IReadOnlyList<string?>? lapGrades = null,
        bool filledInEarlier = false)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Revise");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await using var wallVersion = await WallVersionLock.ShareForBoulderAsync(db, boulderId);

            var boulder = await db.Boulders
                .Include(b => b.BoulderHolds)
                .Include(b => b.Setters)
                .FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder == null)
            {
                _logger.LogWarning("Revise failed: boulder {BoulderId} not found for user {UserId}", boulderId, user.Id);
                throw new InvalidOperationException("Boulder not found");
            }

            // A boulder's creator may revise it, and so may any of its setters (co-setters) and any
            // wall admin — an admin may revise ANY historic boulder on their wall, not only the ones
            // they set themselves. NOTE: extending revise rights to wall moderators (WallRole.Moderator)
            // is a possible follow-up but deliberately not done here.
            var isCreator = boulder.CreatedByUserId == user.Id;
            var isSetter = boulder.Setters.Any(s => s.UserId == user.Id);
            var isAdmin = !isCreator && !isSetter
                && await WallAdminGuard.IsWallAdminAsync(db, boulder.WallId, user.Id, CancellationToken.None);
            if (!isCreator && !isSetter && !isAdmin)
            {
                _logger.LogWarning(
                    "Revise denied: user {UserId} is neither creator {OwnerUserId}, a setter, nor an admin of wall for boulder {BoulderId}",
                    user.Id, boulder.CreatedByUserId, boulderId);
                throw new UserFacingException(CreatorOrAdminRevisionMessage);
            }

            // A form that only switched the scale sends 6A as "V2", which alone would be read as 5+.
            (grade, lapGrades) = (GradeScale.KeepStored(grade, boulder.Grade), LapGrades.KeepStored(lapGrades, boulder.LapGrades));
            (grade, lapGrades) = await SettleInBetweenAsync(db, boulder.WallId, boulderId, (grade, lapGrades), filledInEarlier);
            if (!boulder.IsHistoric && !boulder.IsDraft)
            {
                // A live/published boulder. An offline replay of an already-applied revise arrives
                // here after the first apply flipped IsHistoric off; if the requested state already
                // matches what is stored, this is that replay: return the boulder unchanged so the
                // queue records a success.
                if (RevisionIsNoOp(boulder, updatedHolds, name, grade, kickboardFootholdsOn, handsFollowFeet, footColorOnly, noMatch, setterUserIds, customRule, styles, holdType, lapGrades))
                {
                    // ...except that reviewing a boulder and concluding nothing needs to change IS
                    // the point of the review: the setter opened it, checked it against the new
                    // photos and signed it off. Clearing the flag here keeps the replay idempotent
                    // anyway, because the first apply already left it false and a second pass then
                    // writes nothing.
                    if (updatedHolds is not null && boulder.NeedsReview)
                    {
                        boulder.NeedsReview = false;
                        boulder.LostHold = false;
                        await db.SaveChangesAsync();
                        if (wallVersion is not null)
                        {
                            await wallVersion.CommitAsync();
                        }

                        _logger.LogInformation(
                            "Boulder {BoulderId} signed off as reviewed by {UserId} with no other change",
                            boulderId, user.Id);
                    }

                    return boulder;
                }

                // A live boulder that others have already sent used to be locked to name+grade edits
                // only. That block is now lifted for the creator, a setter, or a wall admin: they may
                // re-edit the holds in place even after others' sends (the existing ascents stay
                // attached to the boulder). The guard above already guarantees the reviser is one of
                // those, so this only fires for a non-creator/non-setter/non-admin — a case that is not
                // reachable here but kept explicit so HasBeenSentByOthersAsync and the const keep meaning.
                if (!isCreator && !isSetter && !isAdmin)
                {
                    var sentByOthers = await db.Attempts.AnyAsync(a =>
                        a.BoulderId == boulderId
                        && a.UserId != boulder.CreatedByUserId
                        && (a.Type == AttemptType.Send || a.Type == AttemptType.Flash));
                    if (sentByOthers)
                    {
                        _logger.LogWarning("Revise rejected: boulder {BoulderId} has already been sent by others", boulderId);
                        throw new UserFacingException(SentByOthersRevisionMessage);
                    }
                }
            }

            // null holds = a metadata-only save (name, grade, rules, setters): the stored holds stay as they are, and
            // so does the review state. A historic or draft boulder has no such save, its holds must be supplied.
            if (updatedHolds is null && (boulder.IsHistoric || boulder.IsDraft))
            {
                throw new UserFacingException("Select at least one hold");
            }

            if (updatedHolds is { Count: 0 } && !boulder.IsDraft)
            {
                _logger.LogWarning("Revise rejected: boulder {BoulderId} has no holds", boulderId);
                throw new UserFacingException("Select at least one hold");
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                ProhibitedWordList.EnsureAllowedChange(name, boulder.Name);
                boulder.Name = name.Trim();
            }

            // "" clears the grade, as "" clears the foot colour; null leaves it alone.
            var (gradeBefore, lapGradesBefore) = (boulder.Grade, boulder.LapGrades);
            if (grade != null)
            {
                boulder.Grade = NormalizeGrade(grade);
            }

            if (lapGrades != null)
            {
                EnsureLapGrades(boulder.Grade, lapGrades);
                boulder.LapGrades = LapGrades.Normalize(lapGrades);
            }
            else if (boulder.Grade is null)
            {
                // No grade, no circuit: also for an older app that clears the grade and knows nothing of lap grades.
                boulder.LapGrades = null;
            }

            await GradeVoteQuery.SettleChangedAsync(db, boulder, gradeBefore, lapGradesBefore);

            if (kickboardFootholdsOn.HasValue)
            {
                boulder.KickboardFootholdsOn = kickboardFootholdsOn.Value;
            }

            if (handsFollowFeet.HasValue)
            {
                boulder.HandsFollowFeet = handsFollowFeet.Value;
            }

            if (footColorOnly != null)
            {
                boulder.FootColorOnly = NormalizeFootColor(footColorOnly);
            }

            boulder.NoMatch = noMatch;

            // Past the creator / setter / admin guard above, so only someone who may edit the boulder
            // can set the rule. null leaves it alone; "" (or blanks) clears it.
            if (customRule != null)
            {
                boulder.CustomRule = BoulderCustomRule.Normalize(customRule, boulder.CustomRule);
            }

            // Null leaves the tags as they are, so a revision from a caller that does not know them (an offline replay,
            // the API) never wipes them; the boulder keeps its row, so they carry into the new generation.
            if (styles.HasValue)
            {
                var next = BoulderStyles.Normalize(styles.Value);
                await WallStyleQueries.EnsureCanAddAsync(db, boulder.WallId, next, boulder.Styles);
                boulder.Styles = next;
            }

            // Null leaves the hold types as they are, like the tags; a change with no types clears them.
            if (holdType is { } change)
            {
                // A stray bit is refused even outside the change's scope, where ApplyTo would drop it unseen.
                if (BoulderHoldTypes.Normalize(change.Types) != change.Types)
                {
                    throw new UserFacingException("Unknown hold type.");
                }

                var nextHoldTypes = change.ApplyTo(boulder.HoldTypes);
                await WallHoldTypeQueries.EnsureCanAddAsync(db, boulder.WallId, nextHoldTypes, boulder.HoldTypes);
                boulder.HoldTypes = nextHoldTypes;
            }

            if (updatedHolds is not null)
            {
                await EnsureHoldsOnWallAsync(db, boulder.WallId, updatedHolds);
                await EnsureHoldsCurrentAsync(db, boulder.WallId, updatedHolds.Select(h => h.HoldId), boulder);
                await EnsureNoUnconfirmedHoldAddedAsync(db, updatedHolds, boulder.BoulderHolds.Select(bh => bh.HoldId).ToList());
                db.BoulderHolds.RemoveRange(boulder.BoulderHolds);
                foreach (var h in EnforceHandsFollowFeet(updatedHolds, boulder.HandsFollowFeet))
                {
                    db.BoulderHolds.Add(new BoulderHold
                    {
                        BoulderId = boulderId,
                        HoldId = h.HoldId,
                        Type = h.Type,
                        Usage = h.Usage,
                    });
                }
            }

            // Replace the setter set when the caller supplied one (null = leave untouched).
            if (setterUserIds != null)
            {
                db.BoulderSetters.RemoveRange(boulder.Setters);
                await AddSettersAsync(db, boulderId, boulder.WallId, setterUserIds);
            }

            // Remapping onto the current hold model resolves both staleness flags (only when holds were supplied).
            if (updatedHolds is not null)
            {
                // Only a boulder an update froze and archived (a hold of it was gone) comes back out of the archive with
                // its revision; one archived by hand stays there. Read before the flags change, so a queued offline
                // revise replayed later decides the same way.
                var backFromUpdate = boulder.IsHistoric && boulder.IsArchived && boulder.ArchivedByUpdate;
                boulder.IsHistoric = false;
                boulder.LostHold = false;
                boulder.NeedsReview = false;
                if (backFromUpdate)
                {
                    boulder.IsArchived = false;
                    boulder.ArchivedAt = null;
                    boulder.ArchivedByUpdate = false;
                }

                var wallGeneration = await db.Walls
                    .Where(w => w.Id == boulder.WallId)
                    .Select(w => (int?)w.CurrentGeneration)
                    .FirstOrDefaultAsync();
                if (wallGeneration is { } generation)
                {
                    boulder.Generation = generation;
                }
            }

            await db.SaveChangesAsync();
            if (wallVersion is not null)
            {
                await wallVersion.CommitAsync();
            }

            _logger.LogInformation(
                "Boulder {BoulderId} revised on wall {WallId} by {UserId}",
                boulderId, boulder.WallId, user.Id);

            await _activityLogService.LogAsync(boulder.WallId, boulderId, ActivityType.BoulderRevised);
            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
