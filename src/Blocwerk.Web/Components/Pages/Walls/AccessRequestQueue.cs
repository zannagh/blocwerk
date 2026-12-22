// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// What the wall's "Requests" card holds: the pending requests, the four decisions, and who is blocked from asking. Every rule (who may read the queue,
/// who may decide, once only) is the service's; this keeps the list and turns a refusal into a line to show. A caller who is no
/// admin, or a wall that is not public any more, leaves the list empty, so the card has nothing to show.
/// </summary>
/// <param name="requests">The service.</param>
public sealed class AccessRequestQueue(IWallAccessRequestService requests)
{
    /// <summary>The line after an unblock.</summary>
    public const string Unblocked = "Unblocked. This account can ask to join again.";

    private const string NotAdmin = "You can't decide requests for this wall.";

    /// <summary>What this admin reported: still pending for the others, so a later read must not bring it back here.</summary>
    private readonly HashSet<Guid> hidden = [];

    private List<AccessRequestItem> pending = [];
    private List<BlockedRequesterItem> blocked = [];

    /// <summary>The last refusal or unblock, kept until the next decision so it stays readable when the last row goes.</summary>
    public string? Message { get; private set; }

    /// <summary>True when the card has something to show: a waiting request, a blocked account, or the last line. Otherwise there is no card.</summary>
    public bool Visible => pending.Count > 0 || blocked.Count > 0 || Message is not null;

    /// <summary>The pending requests, oldest first.</summary>
    public IReadOnlyList<AccessRequestItem> Pending => pending;

    /// <summary>The accounts that may not ask again, last blocked first.</summary>
    public IReadOnlyList<BlockedRequesterItem> Blocked => blocked;

    /// <summary>Reads the wall's pending requests and its blocked accounts.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when both lists are read.</returns>
    public async Task LoadAsync(Guid wallId, CancellationToken ct = default)
    {
        try
        {
            pending = [.. (await requests.PendingAsync(wallId, ct)).Where(p => !hidden.Contains(p.Id))];
            blocked = [.. await requests.BlockedAsync(wallId, ct)];
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or AccessRequestsUnavailableException)
        {
            pending = [];
            blocked = [];
        }
    }

    /// <summary>Takes a request off the list for this admin, after they reported it.</summary>
    /// <param name="requestId">The request.</param>
    public void Hide(Guid requestId)
    {
        hidden.Add(requestId);
        pending.RemoveAll(p => p.Id == requestId);
    }

    /// <summary>Decides one request and takes it off the list.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="item">The request.</param>
    /// <param name="action">The decision.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A line to show when the decision was refused; null when it is saved.</returns>
    public async Task<string?> DecideAsync(Guid wallId, AccessRequestItem item, AccessRequestAction action, CancellationToken ct = default)
    {
        Message = await TryDecideAsync(wallId, item, action, ct);
        if (Message is null && action == AccessRequestAction.DeclineAndBlock)
        {
            await LoadAsync(wallId, ct);
        }

        return Message;
    }

    /// <summary>Takes a block back and says so in <see cref="Message"/>.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="item">The blocked account.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the block is gone, or was refused.</returns>
    public async Task UnblockAsync(Guid wallId, BlockedRequesterItem item, CancellationToken ct = default)
    {
        try
        {
            await requests.UnblockAsync(wallId, item.Id, ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or AccessRequestsUnavailableException)
        {
            Message = NotAdmin;
            return;
        }

        blocked.RemoveAll(b => b.Id == item.Id);
        Message = Unblocked;
    }

    private async Task<string?> TryDecideAsync(Guid wallId, AccessRequestItem item, AccessRequestAction action, CancellationToken ct)
    {
        try
        {
            await requests.DecideAsync(wallId, item.Id, action, ct);
        }
        catch (UserFacingException ex)
        {
            if (ex.Message == WallAccessRequestService.AlreadyDecided)
            {
                // Another admin was first: the row is gone for everybody.
                pending.RemoveAll(p => p.Id == item.Id);
            }
            else
            {
                // Refused for another reason (a suspended requester, somebody who joined meanwhile): say why, and read the queue again.
                await LoadAsync(wallId, ct);
            }

            return ex.Message;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or AccessRequestsUnavailableException)
        {
            return NotAdmin;
        }

        pending.RemoveAll(p => p.Id == item.Id);
        return null;
    }
}
