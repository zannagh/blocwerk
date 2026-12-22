// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymRequestService"/>
/// <remarks>The side of the person who asks; the app admins' side is in <c>GymRequestService.Admin.cs</c>.</remarks>
public sealed partial class GymRequestService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    BlocwerkSettings settings,
    ILogger<GymRequestService> logger,
    IPushNotificationService? push = null,
    IEmailSender? mail = null,
    IKioskContext? kiosk = null) : IGymRequestService
{
    /// <summary>How many gyms one account asks for in 24 hours, those taken back included.</summary>
    public const int DailyLimit = 3;

    /// <summary>The refusal past <see cref="DailyLimit"/>.</summary>
    public const string LimitMessage = "You can suggest at most 3 gyms a day.";

    /// <summary>The refusal of a missing or too long reason.</summary>
    public const string ReasonMessage = "Say why the gym should be added (at most 1000 characters).";

    /// <summary>The refusal of a website that is no web address.</summary>
    public const string WebsiteMessage = "The website must start with http:// or https:// (at most 256 characters).";

    /// <summary>The answer for a request that is not there, not the caller's, or no longer waiting.</summary>
    public const string NotWaitingMessage = "This request is no longer waiting for an answer.";

    // One at a time per account, so that quick taps cannot pass the daily limit together.
    private static readonly KeyedAsyncLocks<Guid> Asking = new();

    /// <inheritdoc />
    public async Task<GymRequestView> AskAsync(GymRequestDraft draft, CancellationToken ct = default)
    {
        var (name, address) = GymService.Validate(new GymDraft(draft.Name, GymKind.Gym, draft.Address, null, null, null));
        var (website, reason) = (Website(draft.Website), Text(draft.Reason, GymRequest.ReasonMaxLength, ReasonMessage));
        if (!Enum.IsDefined(draft.Relation))
        {
            throw new UserFacingException("Say what you have to do with the gym.");
        }

        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        TermsGuard.EnsureAccepted(user, kiosk);
        var request = new GymRequest { UserId = user.Id, Name = name, Address = address, Website = website, Relation = draft.Relation, Reason = reason };
        await Asking.RunAsync(
            user.Id,
            async () =>
            {
                var since = DateTimeOffset.UtcNow.AddDays(-1);
                if (await db.GymRequests.CountAsync(r => r.UserId == user.Id && r.CreatedAt > since, ct) >= DailyLimit)
                {
                    throw new UserFacingException(LimitMessage);
                }

                db.GymRequests.Add(request);
                return await db.SaveChangesAsync(ct);
            },
            ct);
        logger.LogInformation("Gym request {RequestId} made by {UserId}", request.Id, user.Id);
        await TellAdminsAsync(db, request, user, ct);
        return View(request);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymRequestView>> MineAsync(CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        return (await db.GymRequests.AsNoTracking().Where(r => r.UserId == user.Id).OrderByDescending(r => r.CreatedAt).ToListAsync(ct))
            .Select(View).ToList();
    }

    /// <inheritdoc />
    public async Task WithdrawAsync(Guid requestId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(ct);
        await using var held = db;
        var taken = await db.GymRequests
            .Where(r => r.Id == requestId && r.UserId == user.Id && r.Status == GymRequestStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, GymRequestStatus.Withdrawn), ct);
        if (taken == 0)
        {
            throw new UserFacingException(NotWaitingMessage);
        }
    }

    private static GymRequestView View(GymRequest r) =>
        new(r.Id, r.Name, r.Address, r.Website, r.Relation, r.Reason, r.Status, r.CreatedAt, r.Answer, r.GymId);

    // Shown to app admins as a link: a web address and nothing else.
    private static string? Website(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var website = text.Trim();
        return website.Length <= GymRequest.WebsiteMaxLength
               && Uri.TryCreate(website, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? website
            : throw new UserFacingException(WebsiteMessage);
    }

    private static string Text(string? text, int longest, string refusal)
    {
        var clean = text?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > longest)
        {
            throw new UserFacingException(refusal);
        }

        ProhibitedWordList.EnsureAllowed(clean);
        return clean;
    }

    private async Task TellAdminsAsync(BlocwerkDbContext db, GymRequest request, User user, CancellationToken ct)
    {
        if (push is not null)
        {
            await push.NotifyGymRequestedAsync((await ContentReportService.AppAdminIdsAsync(db, ct)).Where(id => id != user.Id).ToList());
        }

        if (mail is { IsConfigured: true } && !string.IsNullOrWhiteSpace(settings.GymRequestEmail))
        {
            await GymRequestMail.SendAsync(mail, settings.GymRequestEmail, request, user.Name, logger, ct);
        }
    }

    // The caller and a context of theirs. Signed out, suspended, deleted or on a tablet: refused before anything is read.
    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Suggesting a gym");
        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsSuspended || user.DeletedAt is not null)
        {
            throw new UnauthorizedAccessException("This account can't suggest gyms.");
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }
}
