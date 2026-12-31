// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>The person's walls and boulders: updates to review and disputed grades.</content>
public sealed partial class AttentionService
{
    private async Task AddUpdatesAsync(List<AttentionEntry> found, BlocwerkDbContext db, AttentionViewer viewer, CancellationToken ct)
    {
        var rows = await AttentionWaiting.Updates(db, viewer.User.Id).Select(r => new { r.Id, r.WallId, r.UpdatedAt }).ToListAsync(ct);
        var names = await WallNamesAsync(db, rows.Select(r => r.WallId).Distinct().ToList(), ct);
        foreach (var row in rows.DistinctBy(r => r.WallId))
        {
            var first = await refreshes.IsFirstSetupAsync(row.WallId);
            var wall = names.GetValueOrDefault(row.WallId) ?? "Your wall";
            var title = first ? $"{wall}: your wall is ready" : $"{wall}: an update is ready for review";
            found.Add(new AttentionEntry(AttentionKind.WallUpdate, row.Id, title, row.UpdatedAt, $"/walls/{row.WallId}/update")
            {
                Detail = first
                    ? "Check the holds we found, then apply to open the wall to climbers."
                    : "Check the new photos and holds, then apply. The wall stays as it is until you do.",
                LinkText = first ? "Check the holds" : "Review the update",
                WallId = row.WallId,
            });
        }
    }

    private async Task AddDisputesAsync(List<AttentionEntry> found, BlocwerkDbContext db, AttentionViewer viewer, CancellationToken ct)
    {
        var disputes = await AttentionDisputes.DecidableAsync(db, viewer.User.Id, ct);
        if (disputes.Count == 0)
        {
            return;
        }

        var ids = disputes.Select(d => d.BoulderId).ToList();
        var boulders = await db.Boulders.IgnoreQueryFilters().Where(b => ids.Contains(b.Id))
            .Select(b => new { b.Id, b.Name, b.WallId, b.CreatedByUserId, Wall = b.Wall.Name, GymId = b.Wall.Kind == WallKind.Section ? b.Wall.GymId : null })
            .ToDictionaryAsync(b => b.Id, ct);
        var opened = await db.GradeDiscussions.IgnoreQueryFilters().Where(d => ids.Contains(d.BoulderId) && d.ResolvedAt == null)
            .Select(d => new { d.BoulderId, d.Lap, d.OpenedAt }).ToListAsync(ct);
        var setters = await db.BoulderSetters.IgnoreQueryFilters().Where(s => ids.Contains(s.BoulderId) && s.UserId == viewer.User.Id)
            .Select(s => s.BoulderId).ToListAsync(ct);
        foreach (var (boulderId, lap, tally) in disputes)
        {
            var boulder = boulders[boulderId];
            var leading = tally.Leading();
            var question = Question(lap, tally, leading[0].Grade, viewer.User.PreferFontGrades);
            var whose = boulder.CreatedByUserId == viewer.User.Id || setters.Contains(boulderId) ? "Your boulder on" : "Boulder on";
            var votes = leading.Count == 1 ? "1 vote says" : $"{leading.Count} votes say";
            var at = opened.FirstOrDefault(d => d.BoulderId == boulderId && d.Lap == lap)?.OpenedAt ?? leading[0].CreatedAt;
            var name = lap == 1 ? boulder.Name : $"{boulder.Name}, lap {lap}";
            found.Add(new AttentionEntry(
                AttentionKind.DisputedGrade, boulderId, $"{name}: {question.SetLabel} or {question.MoveLabel}?", at, $"/walls/{boulder.WallId}/boulders/{boulderId}")
            {
                Detail = $"{whose} {boulder.Wall} · {votes} {question.MoveLabel}",
                LinkText = "Grade discussion",
                WallId = boulder.WallId,
                GymId = boulder.GymId,
                Grade = question,
                Answers = [AttentionAnswer.MoveGrade, AttentionAnswer.KeepGrade],
            });
        }
    }

    private static AttentionGradeQuestion Question(int lap, GradeVoteTally tally, string moveTo, bool font)
    {
        var set = GradeScale.Display(tally.SetGrade!, font);
        var to = GradeScale.Display(moveTo, font);

        // Two Font grades can read the same in V: then the new one is named in Font, as on the boulder's page.
        return new AttentionGradeQuestion(
            lap,
            tally.SetGrade!,
            set,
            moveTo,
            to == set ? moveTo : to,
            new GradeSeen(tally.SetGrade, tally.Counts().ToDictionary(c => c.Grade, c => c.Count)));
    }
}
