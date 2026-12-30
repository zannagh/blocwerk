// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Levels;

/// <inheritdoc />
public sealed partial class GymGradeLevelService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GymGradeLevelService> logger,
    IKioskContext? kiosk = null) : IGymGradeLevelService
{
    /// <summary>The refusal for anybody who does not run the gym.</summary>
    public const string NotAllowed = "Only the gym's admins and moderators can change its grades.";

    /// <summary>The refusal of a level that is not this gym's, or gone meanwhile.</summary>
    public const string ChangedMessage = "The levels changed meanwhile. Take another look.";

    /// <inheritdoc />
    public async Task<GymGradeTable> GetAsync(Guid gymId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(gymId, ct);
        var on = await db.Gyms.Where(g => g.Id == gymId).Select(g => g.UsesGradeLevels).SingleAsync(ct);
        var levels = await Levels(db, gymId).AsNoTracking().ToListAsync(ct);
        return new GymGradeTable(on, levels) { Used = (await UsedAsync(db, gymId, ct)).ToHashSet() };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GradeLevelChange>> PreviewAsync(
        Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct = default)
    {
        var clean = GradeLevelRules.Checked(rows);
        await using var db = await OpenAsync(gymId, ct);
        var gym = await db.Gyms.AsNoTracking().SingleAsync(g => g.Id == gymId, ct);
        return gym.UsesGradeLevels
            ? [.. GradeLevelMoves.Summed(await FollowersAsync(db, gymId, clean, ct)), .. await OpenTopChangesAsync(db, gymId, clean, ct)]
            : [];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GradeLevelChange>> SaveAsync(
        Guid gymId, IReadOnlyList<GradeLevelRow> rows, string seen, CancellationToken ct = default)
    {
        var clean = GradeLevelRules.Checked(rows);
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var gym = await LockAsync(db, gymId, ct);
        await EnsureSeenAsync(db, gym, seen, ct);
        var moves = gym.UsesGradeLevels ? await FollowersAsync(db, gymId, clean, ct) : [];
        var changes = GradeLevelMoves.Summed(moves);
        await StoreAsync(db, gymId, clean, ct);
        Log(db, gym, GymLogType.GradeLevelsChanged, $"{changes.Sum(c => c.Boulders)} boulders changed their grade");
        var voted = gym.UsesGradeLevels ? await GradeLevelMoves.VotedInLevelsAsync(db, gymId, ct) : [];
        var touched = await GradeLevelMoves.ApplyAsync(db, gymId, moves, voted, ct);
        await GymMapBoulderWrites.SaveAcrossSectionsAsync(db, ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, touched, CancellationToken.None);
        logger.LogInformation("Levels of gym {GymId} saved: {Count} boulders changed their grade", gymId, changes.Sum(c => c.Boulders));
        return changes;
    }

    private static IQueryable<GymGradeLevel> Levels(BlocwerkDbContext db, Guid gymId) =>
        db.GymGradeLevels.Where(l => l.GymId == gymId).OrderBy(l => l.IsRetired).ThenBy(l => l.Position).ThenBy(l => l.Id);

    // The standing boulders with only a level whose "counts as" this table changes, with their new grade.
    private static async Task<List<(Boulder Boulder, string Grade)>> FollowersAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct)
    {
        var stored = await Levels(db, gymId).AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.CountsAs, ct);
        var changed = rows.Where(r => r.Id is { } id && stored.TryGetValue(id, out var was) && was != r.CountsAs)
            .ToDictionary(r => r.Id!.Value, r => r.CountsAs);
        var ids = changed.Keys.ToList();
        var rough = await GradeLevelMoves.SectionBoulders(db, gymId)
            .Where(b => !b.IsArchived && !b.GradeIsExact && b.GradeLevelId != null && ids.Contains(b.GradeLevelId.Value))
            .ToListAsync(ct);
        return rough.Select(b => (b, changed[b.GradeLevelId!.Value])).ToList();
    }

    // The gym's row and then its boulders, held until the transaction ends: everything is read after them, so a grade set or
    // a vote cast at the same moment comes first or waits. Who may is asked again after the wait.
    private static async Task<Gym> LockAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        if (!await GymClimberAccess.RunsGymAsync(db, gymId, db.CurrentUserId, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        var sections = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id).ToListAsync(ct);
        await GymMapBoulderWrites.LockAsync(db, sections, ct);
        return await db.Gyms.SingleAsync(g => g.Id == gymId, ct);
    }

    private static async Task EnsureSeenAsync(BlocwerkDbContext db, Gym gym, string seen, CancellationToken ct)
    {
        var now = new GymGradeTable(gym.UsesGradeLevels, await Levels(db, gym.Id).AsNoTracking().ToListAsync(ct));
        if (now.Stamp != seen)
        {
            throw new UserFacingException(ChangedMessage);
        }
    }

    private static void Log(BlocwerkDbContext db, Gym gym, GymLogType type, string? details = null)
    {
        gym.UpdatedAt = DateTimeOffset.UtcNow;
        db.GymLog.Add(new GymLogEntry { GymId = gym.Id, ActorId = db.CurrentUserId, Type = type, Details = details });
    }

    private static async Task StoreAsync(BlocwerkDbContext db, Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct)
    {
        var stored = await Levels(db, gymId).ToDictionaryAsync(l => l.Id, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            GymGradeLevel level;
            if (row.Id is { } id)
            {
                level = stored.Remove(id, out var found) ? found : throw new UserFacingException(ChangedMessage);
                (level.Name, level.From, level.To, level.CountsAs) = (row.Name, row.From, row.To, row.CountsAs);
            }
            else
            {
                level = new GymGradeLevel { GymId = gymId, Name = row.Name, From = row.From, To = row.To, CountsAs = row.CountsAs };
                db.GymGradeLevels.Add(level);
            }

            (level.Position, level.IsRetired) = (i, false);
        }

        // What is left out: retired when a boulder has it or somebody voted for it, else gone.
        var used = await UsedAsync(db, gymId, ct);
        foreach (var level in stored.Values)
        {
            if (used.Contains(level.Id))
            {
                level.IsRetired = true;
            }
            else
            {
                db.GymGradeLevels.Remove(level);
            }
        }
    }

    private static Task<List<Guid>> UsedAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        GradeLevelMoves.SectionBoulders(db, gymId).Where(b => b.GradeLevelId != null).Select(b => b.GradeLevelId!.Value)
            .Union(db.GradeVotes.IgnoreQueryFilters().Where(v => db.GymGradeLevels.Any(l => l.Id == v.LevelId && l.GymId == gymId)).Select(v => v.LevelId!.Value))
            .ToListAsync(ct);

    // A context for somebody who runs the gym.
    private async Task<BlocwerkDbContext> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Changing a gym's grades");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        try
        {
            TermsGuard.EnsureAccepted(user, kiosk);
            return await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct)
                ? db
                : throw new UnauthorizedAccessException(NotAllowed);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
