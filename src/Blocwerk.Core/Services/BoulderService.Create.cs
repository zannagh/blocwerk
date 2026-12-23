// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService
{
    public async Task<Boulder> CreateBoulderAsync(
        Guid wallId,
        string name,
        string? grade,
        List<BoulderHoldInput> holds,
        bool isDraft = false,
        bool kickboardFootholdsOn = true,
        bool handsFollowFeet = true,
        string? footColorOnly = null,
        Guid? id = null,
        bool noMatch = false,
        IReadOnlyList<Guid>? setterUserIds = null,
        string? customRule = null,
        BoulderStyle styles = BoulderStyle.None,
        Guid? variantOfBoulderId = null,
        bool keepOnOldWall = false,
        IReadOnlyList<string?>? lapGrades = null,
        bool filledInEarlier = false)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Create", wallId);
        try
        {
            holds = EnforceHandsFollowFeet(holds, handsFollowFeet);

            // Resolve WHO is setting this before anything else. Almost always a signed-in user; the
            // one exception is an unattended kiosk tablet, which is credited to the Ghost system row
            // and has to earn that with the five checks in KioskAnonymousSetting.
            User? user = null;
            var anonymousKiosk = false;
            try
            {
                user = await _currentUserService.GetCurrentUserAsync();
            }
            catch (UnauthorizedAccessException)
            {
                anonymousKiosk = true;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync();

            // Guid.Empty opens the membership half of the wall query filter, exactly as it does for
            // an anonymous kiosk READ (see GetBoulderAsync). It is safe here for the same reason and
            // only for that reason: every context this session creates is stamped with the tablet's
            // own wall id, and the grant below has already pinned wallId to that same wall.
            db.CurrentUserId = anonymousKiosk ? Guid.Empty : user!.Id;

            if (anonymousKiosk)
            {
                await EnsureAnonymousKioskCreateAllowedAsync(db, wallId);
            }

            var creatorId = anonymousKiosk ? GhostUser.Id : user!.Id;

            // Idempotent replay: a queued offline create that reaches the server twice must not
            // insert a second boulder. The client mints the id, so an existing row under that id is
            // the earlier apply of this very create; return it unchanged rather than re-inserting.
            if (id.HasValue)
            {
                var existing = await db.Boulders
                    .Include(b => b.BoulderHolds)
                    .FirstOrDefaultAsync(b => b.Id == id.Value);

                if (existing != null)
                {
                    if (existing.CreatedByUserId != creatorId)
                    {
                        // A client id colliding with another user's boulder is astronomically
                        // unlikely; surface it as not-found so the queue drops it permanently.
                        _logger.LogWarning(
                            "Create replay rejected: boulder {BoulderId} belongs to {OwnerUserId}, not caller {UserId}",
                            id.Value, existing.CreatedByUserId, creatorId);
                        throw new InvalidOperationException("Boulder not found");
                    }

                    if (existing.WallId != wallId)
                    {
                        // The same client id on another wall is not a replay of this create.
                        throw new UserFacingException(IdOnOtherWallMessage);
                    }

                    return existing;
                }
            }

            await using var wallVersion = await WallVersionLock.ShareAsync(db, wallId);

            // Only the generation is needed: don't load the wall row with its ~10 MB photo blobs.
            var wallGeneration = await db.Walls
                .Where(w => w.Id == wallId)
                .Select(w => (int?)w.CurrentGeneration)
                .FirstOrDefaultAsync();
            if (wallGeneration is null)
            {
                _logger.LogWarning("Create boulder failed: wall {WallId} not found for user {UserId}", wallId, creatorId);
                throw new InvalidOperationException("Wall not found");
            }

            ProhibitedWordList.EnsureAllowed(name);
            (grade, lapGrades) = await SettleInBetweenAsync(db, wallId, variantOfBoulderId, (grade, lapGrades), filledInEarlier);
            EnsureLapGrades(grade, lapGrades);
            var boulder = new Boulder
            {
                Id = id ?? Guid.NewGuid(),
                WallId = wallId,
                Name = name.Trim(),
                Grade = grade,
                LapGrades = LapGrades.Normalize(lapGrades),
                CreatedByUserId = creatorId,
                Generation = wallGeneration.Value,
                KickboardFootholdsOn = kickboardFootholdsOn,
                HandsFollowFeet = handsFollowFeet,
                FootColorOnly = NormalizeFootColor(footColorOnly),
                NoMatch = noMatch,
                CustomRule = BoulderCustomRule.Normalize(customRule),
                Styles = BoulderStyles.Normalize(styles),
                IsDraft = isDraft,
                PublishedAt = isDraft ? null : DateTimeOffset.UtcNow,
            };

            // A variant starts from its original's holds, so those count as already used.
            var originHolds = await AttachToOriginAsync(db, boulder, variantOfBoulderId);
            await EnsureStylesCanBeAddedAsync(db, boulder, variantOfBoulderId);
            await EnsureHoldsOnWallAsync(db, wallId, holds);
            await EnsureCurrentOrKeepAsync(db, boulder, holds.Select(h => h.HoldId).ToList(), keepOnOldWall);
            await EnsureNoUnconfirmedHoldAddedAsync(db, holds, originHolds);
            db.Boulders.Add(boulder);

            foreach (var h in holds)
            {
                db.BoulderHolds.Add(new BoulderHold
                {
                    BoulderId = boulder.Id,
                    HoldId = h.HoldId,
                    Type = h.Type,
                    Usage = h.Usage,
                });
            }

            if (anonymousKiosk)
            {
                // An id in an anonymous request is pure user input, so it is validated against the
                // kiosk CONSENT allow-list and refused outright rather than quietly dropped.
                foreach (var setterId in await KioskAnonymousSetting.ValidateSettersAsync(db, wallId, setterUserIds))
                {
                    db.BoulderSetters.Add(new BoulderSetter { BoulderId = boulder.Id, UserId = setterId });
                }
            }
            else
            {
                await AddSettersAsync(db, boulder.Id, wallId, setterUserIds);
            }

            await db.SaveChangesAsync();
            if (wallVersion is not null)
            {
                await wallVersion.CommitAsync();
            }

            // The write landed, so now it costs budget. Everything that could still have refused it
            // — the setter allow-list, the wall lookup, the save itself — is behind us.
            if (anonymousKiosk)
            {
                RecordAnonymousKioskCreate(wallId);
            }

            BlocwerkMetrics.RecordBoulderCreated(wallId, isDraft);
            _logger.LogInformation(
                "Boulder {BoulderId} created on wall {WallId} by {UserId} (isDraft={IsDraft}, holds={HoldCount}, anonymousKiosk={AnonymousKiosk})",
                boulder.Id, wallId, creatorId, isDraft, holds.Count, anonymousKiosk);

            // Drafts stay out of the activity feed until they are published.
            if (!isDraft)
            {
                if (anonymousKiosk)
                {
                    await _activityLogService.LogAsGhostAsync(wallId, boulder.Id, ActivityType.BoulderCreated, name);
                }
                else
                {
                    await _activityLogService.LogAsync(wallId, boulder.Id, ActivityType.BoulderCreated, name);
                }

                // Notify at the SAME gate as the BoulderCreated activity: only when the boulder goes
                // live, never for a draft (a draft that is published later notifies in PublishBoulderAsync).
                // creatorId is the Ghost id for an anonymous-kiosk create, passed through as-is.
                if (_pushNotificationService is not null && !boulder.IsHistoric)
                {
                    await _pushNotificationService.NotifyBoulderAddedAsync(wallId, boulder.Id, creatorId);
                }
            }

            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// While hands follow feet the boulder has no dedicated footholds, so a
    /// <see cref="HoldUsage.FootOnly"/> mark is contradictory. It is coerced rather than
    /// rejected, so no client can push the boulder into an inconsistent state.
    /// </summary>
    private static List<BoulderHoldInput> EnforceHandsFollowFeet(List<BoulderHoldInput> holds, bool handsFollowFeet)
    {
        if (!handsFollowFeet)
        {
            return holds;
        }

        return holds
            .Select(h => h.Usage == HoldUsage.FootOnly ? h with { Usage = HoldUsage.HandAndFoot } : h)
            .ToList();
    }

    /// <summary>
    /// Inserts a <see cref="BoulderSetter"/> row for each supplied user id that is actually a member
    /// of the wall — non-members (and duplicates) are silently skipped, so an unknown or off-wall id
    /// can never attach a phantom setter. Adds to the change tracker only; the caller saves.
    /// </summary>
    private static async Task AddSettersAsync(
        BlocwerkDbContext db,
        Guid boulderId,
        Guid wallId,
        IReadOnlyList<Guid>? setterUserIds)
    {
        if (setterUserIds is not { Count: > 0 })
        {
            return;
        }

        var distinct = setterUserIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinct.Count == 0)
        {
            return;
        }

        var memberIds = await db.WithoutHidden(db.WallMembers)
            .Where(m => m.WallId == wallId && distinct.Contains(m.UserId))
            .Select(m => m.UserId)
            .ToListAsync();

        foreach (var userId in memberIds)
        {
            db.BoulderSetters.Add(new BoulderSetter { BoulderId = boulderId, UserId = userId });
        }
    }

    private static void EnsureLapGrades(string? grade, IReadOnlyList<string?>? lapGrades)
    {
        if (LapGrades.Error(grade, lapGrades) is { } error)
        {
            throw new UserFacingException(error);
        }
    }

    private static string? NormalizeGrade(string? grade) => string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();

    /// <summary>
    /// An empty foot color means "no foot color rule"; anything else is stored as given.
    /// </summary>
    private static string? NormalizeFootColor(string? footColorOnly) =>
        string.IsNullOrWhiteSpace(footColorOnly) ? null : footColorOnly;
}
