// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>People asking: to join a wall, for a gym, for a wall of their own, to run a gym.</content>
public sealed partial class AttentionService
{
    private async Task AddAccessRequestsAsync(List<AttentionEntry> found, BlocwerkDbContext db, AttentionViewer viewer, CancellationToken ct)
    {
        if (!publicWalls.Enabled)
        {
            return;
        }

        var walls = await AttentionWaiting.AccessRequests(db, viewer.User.Id).Select(r => r.WallId).Distinct().ToListAsync(ct);
        var names = await WallNamesAsync(db, walls, ct);
        foreach (var wallId in walls)
        {
            var rows = await accessRequests.PendingAsync(wallId, ct);
            found.AddRange(rows.Select(r => Entry(r, wallId, names.GetValueOrDefault(wallId) ?? "your wall")));
        }
    }

    internal static AttentionEntry Entry(AccessRequestItem request, Guid wallId, string wall) =>
        new(AttentionKind.AccessRequest, request.Id, $"{request.Name} wants to join {wall}", request.CreatedAt, $"/walls/{wallId}?view=settings")
        {
            Text = request.Note,
            Detail = $"{(request.NameIsTheirOwnChoice ? "Name not checked · " : string.Empty)}{AttentionWords.Age(request.AccountAgeDays)}",
            Email = request.Email,
            EmailConfirmed = request.EmailConfirmed,
            LinkText = "Open the wall",
            WallId = wallId,
            Answers = [AttentionAnswer.Approve, AttentionAnswer.Decline, AttentionAnswer.ApproveAsGuest, AttentionAnswer.DeclineAndBlock],
        };

    // What only an app admin answers.
    private async Task AddAskingAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        await AddSuggestionsAsync(found, db, ct);

        foreach (var wall in await allowances.WaitingAsync(ct))
        {
            var title = $"{wall.AskedBy} asks for {AttentionWords.NextWall(wall.HomeWalls)}";
            found.Add(new AttentionEntry(AttentionKind.WallRequest, wall.Id, title, wall.CreatedAt, $"/attention/wall-requests/{wall.Id}")
            {
                Text = wall.Reason,
                LinkText = "Open the request",
                Answers = [AttentionAnswer.Approve, AttentionAnswer.Decline],
            });
        }

        foreach (var claim in await gymClaims.WaitingAsync(ct))
        {
            var title = $"{claim.AskedBy} asks for {claim.GymName}";
            found.Add(new AttentionEntry(AttentionKind.GymClaim, claim.Id, title, claim.CreatedAt, "/administration/gym-requests")
            {
                Text = claim.Reason,
                Detail = "You choose: join the current admin, or take over",
                LinkText = "Open the claim",
                GymId = claim.GymId,
            });
        }
    }

    private static Task<Dictionary<Guid, string>> WallNamesAsync(BlocwerkDbContext db, List<Guid> wallIds, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().Where(w => wallIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Name, ct);
}
