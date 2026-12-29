// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Grades;

/// <inheritdoc cref="IGradeDisputeThreadService"/>
/// <param name="contexts">The database.</param>
/// <param name="currentUser">Who asks.</param>
/// <param name="logger">The log.</param>
/// <param name="push">Tells the others in the discussion; null in hosts without notices.</param>
/// <param name="kiosk">The tablet, if this is one: it cannot agree to the rules.</param>
/// <param name="sectionNames">The made-up names of a gym's sections.</param>
public sealed partial class GradeDisputeThreadService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<GradeDisputeThreadService> logger,
    IPushNotificationService? push = null,
    IKioskContext? kiosk = null,
    SectionNames? sectionNames = null) : IGradeDisputeThreadService
{
    /// <summary>The refusal of a message when the grade is not disputed (any more).</summary>
    public const string NotOpenMessage = "This grade is not disputed any more.";

    /// <summary>The refusal of a message by somebody who has no say in the grade.</summary>
    public const string NotParticipantMessage = "Vote on the grade first, then join the discussion.";

    /// <summary>The refusal of an empty or too long message.</summary>
    public const string TextMessage = "Write a message of up to 1024 characters.";

    /// <summary>The refusal of a person at the day's limit.</summary>
    public const string LimitMessage = "That's a lot for one day. Please go on tomorrow.";

    /// <summary>Messages one person may write in 24 hours.</summary>
    public const int PerDay = 30;

    private readonly SectionNames names = sectionNames ?? new SectionNames();

    /// <inheritdoc/>
    public async Task<GradeDisputeThread?> GetAsync(Guid boulderId, int lap, bool includeClosed = false, CancellationToken ct = default)
    {
        if (await KioskBylines.UserOrNullAsync(currentUser) is not { } user)
        {
            return null;
        }

        await using var db = await OpenAsync(user, ct);
        var boulder = await db.Boulders.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boulderId, ct);
        if (boulder is null || await GradeVoteAccess.OpenAsync(db, boulder, user.Id, ct) is not { } standing)
        {
            return null;
        }

        var setGrade = LapGrades.GradeFor(boulder.Grade, boulder.LapGrades, lap);
        var disputed = await IsDisputedAsync(db, boulder, lap, setGrade, ct);
        var rounds = db.GradeDiscussions.AsNoTracking().Where(d => d.BoulderId == boulderId && d.Lap == lap);
        var round = disputed
            ? await rounds.FirstOrDefaultAsync(d => d.ResolvedAt == null, ct)
            : await rounds.Where(d => d.ResolvedAt != null).OrderByDescending(d => d.ResolvedAt).FirstOrDefaultAsync(ct);
        if (round is null && !disputed)
        {
            return null;
        }

        // A dispute from before discussions existed has no round yet; the first message opens it.
        round ??= new GradeDiscussion { BoulderId = boulderId, Lap = lap, SetGrade = setGrade };
        var earlier = await EarlierRoundsAsync(db, boulderId, lap, round, ct);
        var ids = new List<Guid>([.. earlier, round.Id]);
        var messages = disputed || includeClosed ? await MessagesAsync(db, boulder, ids, earlier, user, ct) : null;
        var canPost = disputed && standing.MayWrite && await MayTakePartAsync(db, boulder, lap, user.Id, ct);
        return new GradeDisputeThread(
            lap,
            disputed,
            round.SetGrade,
            round.OpenedAt,
            round.ResolvedAt,
            round.ResolvedGrade,
            messages?.Count ?? await db.GradeDiscussionMessages.CountAsync(m => ids.Contains(m.DiscussionId), ct),
            canPost,
            messages ?? []);
    }

    private static async Task<bool> IsDisputedAsync(BlocwerkDbContext db, Boulder boulder, int lap, string? setGrade, CancellationToken ct)
    {
        var votes = (await GradeVoteQuery.CountedAsync(db, [boulder.Id], ct: ct)).Where(v => v.Lap == lap).ToList();
        return new GradeVoteTally(setGrade, votes).IsDisputed;
    }

    // Those who decide on the grade, and those whose vote counts in this round, whether they agree or not: a vote of an
    // earlier round (settled) or of somebody whose log is gone says nothing about this one.
    private static async Task<bool> MayTakePartAsync(BlocwerkDbContext db, Boulder boulder, int lap, Guid userId, CancellationToken ct) =>
        await GradeDeciders.MayDecideAsync(db, boulder.WallId, boulder.Id, userId, othersDisagree: true)
        || (await GradeVoteQuery.CountedAsync(db, [boulder.Id], ct: ct)).Any(v => v.Lap == lap && v.UserId == userId && v.IsOpen);

    private async Task<BlocwerkDbContext> OpenAsync(User user, CancellationToken ct)
    {
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return db;
    }
}
