// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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
        return new GymGradeTable(on, await Levels(db, gymId).AsNoTracking().ToListAsync(ct));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GradeLevelChange>> PreviewAsync(
        Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct = default)
    {
        var clean = GradeLevelRules.Checked(rows);
        await using var db = await OpenAsync(gymId, ct);
        var gym = await db.Gyms.AsNoTracking().SingleAsync(g => g.Id == gymId, ct);
        return gym.UsesGradeLevels ? GradeLevelMoves.Summed(await FollowersAsync(db, gymId, clean, ct)) : [];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GradeLevelChange>> SaveAsync(
        Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct = default)
    {
        var clean = GradeLevelRules.Checked(rows);
        await using var db = await OpenAsync(gymId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId, ct);
        var moves = gym.UsesGradeLevels ? await FollowersAsync(db, gymId, clean, ct) : [];
        var changes = GradeLevelMoves.Summed(moves);
        await StoreAsync(db, gymId, clean, ct);
        await GradeLevelMoves.ApplyAsync(db, moves, ct);
        await GymMapBoulderWrites.SaveAcrossSectionsAsync(db, ct);
        await transaction.CommitAsync(ct);
        await GradeDisputeThreads.LapseAsync(contexts, moves.Select(m => m.Boulder.Id).ToList(), ct);
        logger.LogInformation("Levels of gym {GymId} saved: {Count} boulders changed their grade", gymId, changes.Sum(c => c.Boulders));
        return changes;
    }

    private static IQueryable<GymGradeLevel> Levels(BlocwerkDbContext db, Guid gymId) =>
        db.GymGradeLevels.Where(l => l.GymId == gymId).OrderBy(l => l.IsRetired).ThenBy(l => l.Position);

    // The standing boulders with only a level whose "counts as" this table changes, with their new grade.
    private static async Task<List<(Boulder Boulder, string Grade)>> FollowersAsync(
        BlocwerkDbContext db, Guid gymId, IReadOnlyList<GradeLevelRow> rows, CancellationToken ct)
    {
        var countsAs = rows.Where(r => r.Id is not null).ToDictionary(r => r.Id!.Value, r => r.CountsAs);
        var rough = await GradeLevelMoves.SectionBoulders(db, gymId)
            .Where(b => !b.IsArchived && !b.GradeIsExact && b.GradeLevelId != null)
            .ToListAsync(ct);
        return rough.Where(b => countsAs.ContainsKey(b.GradeLevelId!.Value))
            .Select(b => (b, countsAs[b.GradeLevelId!.Value]))
            .ToList();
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

        // What is left out: retired when a boulder has it, else gone.
        var used = await GradeLevelMoves.SectionBoulders(db, gymId)
            .Where(b => b.GradeLevelId != null).Select(b => b.GradeLevelId!.Value).Distinct().ToListAsync(ct);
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
