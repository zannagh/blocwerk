// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// What the wall's "Requests" card holds: the pending requests and the four decisions. Every rule (who may read the queue,
/// who may decide, once only) is the service's; this keeps the list and turns a refusal into a line to show. A caller who is no
/// admin, or a wall that is not public any more, leaves the list empty, so the card has nothing to show.
/// </summary>
/// <param name="requests">The service.</param>
public sealed class AccessRequestQueue(IWallAccessRequestService requests)
{
    private List<AccessRequestItem> pending = [];

    /// <summary>The last refusal, kept until the next decision so it stays readable when the last row goes.</summary>
    public string? Message { get; private set; }

    /// <summary>True when the card has something to show: a waiting request, or the last refusal. Otherwise there is no card.</summary>
    public bool Visible => pending.Count > 0 || Message is not null;

    /// <summary>The pending requests, oldest first.</summary>
    public IReadOnlyList<AccessRequestItem> Pending => pending;

    /// <summary>Reads the wall's pending requests.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the list is read.</returns>
    public async Task LoadAsync(Guid wallId, CancellationToken ct = default)
    {
        try
        {
            pending = [.. await requests.PendingAsync(wallId, ct)];
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or AccessRequestsUnavailableException)
        {
            pending = [];
        }
    }

    /// <summary>Takes a request off the list for this admin, after they reported it.</summary>
    /// <param name="requestId">The request.</param>
    public void Hide(Guid requestId) => pending.RemoveAll(p => p.Id == requestId);

    /// <summary>Decides one request and takes it off the list.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="item">The request.</param>
    /// <param name="action">The decision.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A line to show when the decision was refused; null when it is saved.</returns>
    public async Task<string?> DecideAsync(Guid wallId, AccessRequestItem item, AccessRequestAction action, CancellationToken ct = default)
    {
        Message = await TryDecideAsync(wallId, item, action, ct);
        return Message;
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
            return "You can't decide requests for this wall.";
        }

        pending.RemoveAll(p => p.Id == item.Id);
        return null;
    }
}
