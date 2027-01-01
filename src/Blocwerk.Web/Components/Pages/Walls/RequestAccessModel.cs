// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The requester's own side of Request Access: where they stand with one wall, and asking. A decline and a block read the
/// same ("not accepted"); a wall that takes no requests, or none at all, has no phase (<see cref="Phase"/> stays null).
/// </summary>
/// <param name="requests">The service.</param>
public sealed class RequestAccessModel(IWallAccessRequestService requests)
{
    /// <summary>The longest note to the admins.</summary>
    public const int MaxNote = 280;

    /// <summary>Where the caller stands; null while unread or when the wall takes no requests.</summary>
    public AccessRequestPhase? Phase { get; private set; }

    /// <summary>What the admins would see of the caller's account; null while unread.</summary>
    public AccessRequestAccount? Account { get; private set; }

    /// <summary>The refusal of the last ask, for the form to show.</summary>
    public string? Error { get; private set; }

    /// <summary>Reads the caller's own standing.</summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the phase is read.</returns>
    public async Task LoadAsync(Guid wallId, CancellationToken ct = default)
    {
        var state = await TryAsync(() => requests.MyStateAsync(wallId, ct));
        (Phase, Account) = (state?.Phase, state?.Account);
    }

    /// <summary>
    /// Asks to join; a second ask while one waits changes nothing. The request says the person was told only when the page
    /// showed them their account.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="note">An optional note to the admins.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the answer is in.</returns>
    public async Task AskAsync(Guid wallId, string? note, CancellationToken ct = default)
    {
        Error = null;
        try
        {
            Phase = (await requests.RequestAsync(wallId, Trimmed(note), null, showsAccount: Account is not null, ct)).Phase;
        }
        catch (Exception ex) when (ex is UserFacingException or AccessRequestLimitException)
        {
            Error = ex.Message;
        }
        catch (AccessRequestsUnavailableException)
        {
            Phase = null;
        }
    }

    /// <summary>What the page says about a phase.</summary>
    /// <param name="phase">The phase.</param>
    /// <returns>The line; "Request sent" for a waiting request, "not accepted" for a decline and for a block alike.</returns>
    public static string Line(AccessRequestPhase phase) => phase switch
    {
        AccessRequestPhase.Pending => "Request sent. The wall's admins will see it.",
        AccessRequestPhase.NotAccepted => "Your request was not accepted.",
        AccessRequestPhase.AlreadyMember => "You are a member of this wall.",
        AccessRequestPhase.NotTakingRequests => "This wall isn't taking requests right now.",
        _ => "Ask the wall's admins to let you in.",
    };

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private async Task<AccessRequestState?> TryAsync(Func<Task<AccessRequestState>> read)
    {
        try
        {
            return await read();
        }
        catch (AccessRequestsUnavailableException)
        {
            return null;
        }
    }
}
