using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Recipient resolution for each domain event. Every method runs through <c>GuardAsync</c>, which
/// no-ops when no push channel is configured, opens the read context and swallows any failure, then fetches
/// the human-readable names and the recipient ids (always excluding the actor), builds a
/// <see cref="PushPayload"/> with a deep-link url and a collapsing tag, and hands off to the shared
/// fan-out.
/// </summary>
public sealed partial class PushNotificationService
{
    private const string FallbackName = "Someone";

    public Task NotifySessionStartedAsync(Guid wallId, Guid actorId) =>
        GuardAsync(nameof(NotifySessionStartedAsync), async db =>
        {
            if (await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var wallName = await WallNameAsync(db, wallId);
            var recipients = await WallMemberIdsAsync(db, wallId, actorId);
            if (recipients.Count == 0)
            {
                return;
            }

            var actor = await ActorNameAsync(db, actorId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"{actor} started a session.",
                Url: $"/walls/{wallId}",
                Tag: $"session-{wallId}");

            await SendToUsersAsync(recipients, payload, NotificationType.SessionStarted);
        });

    public Task NotifyBoulderAddedAsync(Guid wallId, Guid boulderId, Guid actorId) =>
        GuardAsync(nameof(NotifyBoulderAddedAsync), async db =>
        {
            if (await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var wallName = await WallNameAsync(db, wallId);
            var boulder = await db.Boulders
                .Where(b => b.Id == boulderId)
                .Select(b => new { b.Name, b.Grade, b.LapGrades })
                .FirstOrDefaultAsync();
            if (boulder is null)
            {
                return;
            }

            var recipients = await WallMemberIdsAsync(db, wallId, actorId);
            if (recipients.Count == 0)
            {
                return;
            }

            var name = string.IsNullOrWhiteSpace(boulder.Grade) ? boulder.Name : $"{boulder.Name} ({LapGrades.Label(boulder.Grade, boulder.LapGrades)})";
            var payload = new PushPayload(
                Title: $"New boulder on {wallName}",
                Body: name,
                Url: $"/walls/{wallId}/boulders/{boulderId}",
                Tag: $"boulder-{boulderId}");

            await SendToUsersAsync(recipients, payload, NotificationType.BoulderAdded);
        });

    public Task NotifyCommentAsync(Guid boulderId, Guid actorId) =>
        NotifyBoulderTargetedAsync(
            boulderId,
            actorId,
            NotificationType.CommentOnYourBoulder,
            (actor, boulder) => $"{actor} commented on {boulder}.",
            "comment");

    public Task NotifyAscentAsync(Guid boulderId, Guid actorId, bool isFlash, int? laps = null)
    {
        if (!ascents.TryClaim(boulderId, actorId))
        {
            return Task.CompletedTask;
        }

        var verb = isFlash ? "flashed" : "sent";
        var count = laps is { } finished ? $", {LapGrades.Count(finished)}" : string.Empty;
        return NotifyBoulderTargetedAsync(
            boulderId,
            actorId,
            NotificationType.SendOnYourBoulder,
            (actor, boulder) => $"{actor} {verb} {boulder}{count}.",
            "ascent");
    }

    public Task NotifyGradeProposalAsync(Guid boulderId, Guid actorId, string grade, int lap = 1) =>
        GuardAsync(nameof(NotifyGradeProposalAsync), async db =>
        {
            var boulder = await db.Boulders.Where(b => b.Id == boulderId).Select(b => new { b.Name, b.WallId }).FirstOrDefaultAsync();
            if (boulder is null || await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var recipients = await GradeProposalRecipientsAsync(db, boulder.WallId, boulderId, actorId);
            if (recipients.Count == 0 || !gradeVotes.TryClaim(boulderId, actorId))
            {
                return;
            }

            var payload = new PushPayload(
                Title: boulder.Name,
                Body: lap == 1 ? $"Someone voted {grade} for {boulder.Name}." : $"Someone voted {grade} for {lap} laps of {boulder.Name}.",
                Url: $"/walls/{boulder.WallId}/boulders/{boulderId}",
                Tag: $"grade-{boulderId}");

            await SendToUsersAsync(recipients, payload, NotificationType.GradeVoteOnYourBoulder);
        });

    public Task NotifyBetaAsync(Guid boulderId, Guid actorId) =>
        NotifyBoulderTargetedAsync(
            boulderId,
            actorId,
            NotificationType.BetaOnYourBoulder,
            (actor, boulder) => $"{actor} added a beta video to {boulder}.",
            "beta");

    public Task NotifyMemberJoinedAsync(Guid wallId, Guid actorId) =>
        GuardAsync(nameof(NotifyMemberJoinedAsync), async db =>
        {
            if (await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var wallName = await WallNameAsync(db, wallId);
            var recipients = await WallMemberIdsAsync(db, wallId, actorId);
            if (recipients.Count == 0)
            {
                return;
            }

            var actor = await ActorNameAsync(db, actorId);
            var payload = new PushPayload(
                Title: wallName,
                Body: $"{actor} joined the wall.",
                Url: $"/walls/{wallId}",
                Tag: $"member-{wallId}");

            await SendToUsersAsync(recipients, payload, NotificationType.MemberJoined);
        });

    public Task NotifyAppOnlineAsync() =>
        GuardAsync(nameof(NotifyAppOnlineAsync), async db =>
        {
            var recipients = await SubscribedUserIdsAsync(db, adminsOnly: false);
            if (recipients.Count == 0)
            {
                return;
            }

            var payload = new PushPayload(
                Title: "Blocwerk is back online",
                Body: "The app is back up after an update.",
                Url: "/",
                Tag: "app-online");

            await SendToUsersAsync(recipients, payload, NotificationType.AppOnline);
        });

    public Task NotifyDeploymentAsync() =>
        GuardAsync(nameof(NotifyDeploymentAsync), async db =>
        {
            var recipients = await SubscribedUserIdsAsync(db, adminsOnly: true);
            if (recipients.Count == 0)
            {
                return;
            }

            var payload = new PushPayload(
                Title: "Deployment complete",
                Body: "A new version of Blocwerk is live.",
                Url: "/",
                Tag: "deployment");

            await SendToUsersAsync(recipients, payload, NotificationType.AppOnline);
        });

    private Task NotifyBoulderTargetedAsync(
        Guid boulderId,
        Guid actorId,
        NotificationType type,
        Func<string, string, string> bodyBuilder,
        string tagPrefix) =>
        GuardAsync(tagPrefix, async db =>
        {
            if (await IsHiddenAsync(db, actorId))
            {
                return;
            }

            var boulder = await db.Boulders
                .Where(b => b.Id == boulderId)
                .Select(b => new { b.Name, b.WallId })
                .FirstOrDefaultAsync();
            if (boulder is null)
            {
                return;
            }

            var recipients = await BoulderTargetRecipientsAsync(db, boulderId, actorId);
            if (recipients.Count == 0)
            {
                return;
            }

            // In a gym's section by name only who shares their info; no made-up name, which holds for one reader's visit alone.
            // Past the wall filter, which leaves every section out.
            var inSection = await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == boulder.WallId && w.Kind == WallKind.Section);
            var actor = inSection && !await PublicSharingConsent.SharesAsync(db, actorId) ? FallbackName : await ActorNameAsync(db, actorId);
            var payload = new PushPayload(
                Title: boulder.Name,
                Body: bodyBuilder(actor, boulder.Name),
                Url: $"/walls/{boulder.WallId}/boulders/{boulderId}",
                Tag: $"{tagPrefix}-{boulderId}");

            await SendToUsersAsync(recipients, payload, type);
        });

    // A hidden account's doings are announced to nobody. This context has no viewer, so every listed account is hidden.
    private static Task<bool> IsHiddenAsync(Data.BlocwerkDbContext db, Guid actorId) =>
        db.HiddenUserIds().ContainsAsync(actorId);

    private static async Task<string> WallNameAsync(Data.BlocwerkDbContext db, Guid wallId)
    {
        var name = await db.Walls
            .IgnoreQueryFilters()
            .Where(w => w.Id == wallId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(name) ? "your wall" : name;
    }

    /// <summary>
    /// The wall's members, excluding the actor and anyone who blocked them. Internal so the exclusion is unit-testable.
    /// </summary>
    internal static async Task<List<Guid>> WallMemberIdsAsync(Data.BlocwerkDbContext db, Guid wallId, Guid actorId)
    {
        return await db.WallMembers
            .Where(m => m.WallId == wallId && m.UserId != actorId)
            .Where(m => !db.UserBlocks.Any(b => b.BlockerId == m.UserId && b.BlockedId == actorId))
            .Select(m => m.UserId)
            .ToListAsync();
    }

    /// <summary>
    /// The recipients of a setter-targeted event (comment/ascent/beta): the boulder's setters plus
    /// its creator, excluding the actor and anyone who blocked them — never the whole wall. Empty when the boulder is gone.
    /// Internal so the setter+creator resolution is unit-testable.
    /// </summary>
    internal static async Task<List<Guid>> BoulderTargetRecipientsAsync(Data.BlocwerkDbContext db, Guid boulderId, Guid actorId)
    {
        var creatorId = await db.Boulders
            .Where(b => b.Id == boulderId)
            .Select(b => (Guid?)b.CreatedByUserId)
            .FirstOrDefaultAsync();
        if (creatorId is null)
        {
            return [];
        }

        // Past the hidden-accounts filter: a hidden co-setter still hears about their own boulder.
        var setterIds = await db.BoulderSetters
            .IgnoreQueryFilters()
            .Where(s => s.BoulderId == boulderId)
            .Select(s => s.UserId)
            .ToListAsync();

        var blockers = await db.UserBlocks.Where(b => b.BlockedId == actorId).Select(b => b.BlockerId).ToListAsync();
        return setterIds
            .Append(creatorId.Value)
            .Where(id => id != actorId && !blockers.Contains(id))
            .Distinct()
            .ToList();
    }

    /// <summary>Whoever decides on the grade (<see cref="GradeDeciders"/>), except the proposer and anyone who blocked them.</summary>
    internal static async Task<List<Guid>> GradeProposalRecipientsAsync(Data.BlocwerkDbContext db, Guid wallId, Guid boulderId, Guid actorId)
    {
        var deciders = await GradeDeciders.SettersAsync(db, boulderId);
        if (deciders.Count == 0)
        {
            deciders = await WallAdminIdsAsync(db, wallId);
        }

        var blockers = await db.UserBlocks.Where(b => b.BlockedId == actorId).Select(b => b.BlockerId).ToListAsync();
        return deciders.Where(id => id != actorId && !blockers.Contains(id)).ToList();
    }

    private static async Task<List<Guid>> SubscribedUserIdsAsync(Data.BlocwerkDbContext db, bool adminsOnly)
    {
        // Anyone who can receive anything: a browser subscription or the companion app's token.
        var users = db.Users.Where(u => u.DeletedAt == null
            && (u.PushSubscriptions.Any() || db.ApnsDevices.Any(d => d.UserId == u.Id)));
        if (adminsOnly)
        {
            users = users.Where(u => u.Role == IdentityRole.Admin);
        }

        return await users.Select(u => u.Id).ToListAsync();
    }

    private static async Task<string> ActorNameAsync(Data.BlocwerkDbContext db, Guid actorId)
    {
        var actor = await db.Users
            .IgnoreQueryFilters()
            .Where(u => u.Id == actorId)
            .Select(u => new { u.CustomDisplayName, u.DisplayName })
            .FirstOrDefaultAsync();
        if (actor is null)
        {
            return FallbackName;
        }

        var name = string.IsNullOrWhiteSpace(actor.CustomDisplayName) ? actor.DisplayName : actor.CustomDisplayName;
        return string.IsNullOrWhiteSpace(name) ? FallbackName : name;
    }
}
