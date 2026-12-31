// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>Gym suggestions, each with the listed gyms that look like it.</content>
public sealed partial class AttentionService
{
    private const int NamedGyms = 3;

    private async Task AddSuggestionsAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        var requests = await gymRequests.WaitingAsync(ct);
        if (requests.Count == 0)
        {
            return;
        }

        var listed = await db.Gyms.IgnoreQueryFilters().Where(g => !g.IsHidden).Select(g => new { g.Name, g.Address }).ToListAsync(ct);
        foreach (var request in requests)
        {
            // The rule of the gym search: the name holds the suggested one, the address its town.
            var name = request.Name.Trim();
            var town = request.Address[(request.Address.LastIndexOf(',') + 1)..].Trim();
            var similar = name.Length < 2
                ? []
                : listed.Where(g => g.Name.Contains(name, StringComparison.OrdinalIgnoreCase) && g.Address.Contains(town, StringComparison.OrdinalIgnoreCase))
                    .Select(g => g.Name).Order().ToList();
            found.Add(Entry(request, similar));
        }
    }

    private static AttentionEntry Entry(GymRequestView request, List<string> similar)
    {
        var like = similar.Count == 0 ? "no similar gym" : $"similar: {string.Join(", ", similar.Take(NamedGyms))}";
        if (similar.Count > NamedGyms)
        {
            like += $" and {similar.Count - NamedGyms} more";
        }

        return new AttentionEntry(AttentionKind.GymSuggestion, request.Id, request.Name, request.CreatedAt, "/administration/gym-requests")
        {
            Text = request.Reason,
            Detail = $"{request.Address} · asked by {request.AskedBy}, who {AttentionWords.Relation(request.Relation)} · {like}",
            LinkText = "Open the suggestion",
            Name = request.Name,
            Address = request.Address,
            Website = request.Website,
            Answers = request.CanApprove ? [AttentionAnswer.Approve, AttentionAnswer.Decline] : [AttentionAnswer.Decline],
        };
    }
}
