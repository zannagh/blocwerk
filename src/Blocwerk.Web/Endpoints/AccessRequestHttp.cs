// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// What Request Access answers over HTTP, for the web routes and the device routes alike, so both give the same status for
/// the same case. A wall that takes no requests, the switch being off and a stranger's guess at an admin route are one bare 404.
/// </summary>
internal static class AccessRequestHttp
{
    /// <summary>The words an admin's decision takes in a request body.</summary>
    private static readonly Dictionary<string, AccessRequestAction> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["approve"] = AccessRequestAction.Approve,
        ["approveAsGuest"] = AccessRequestAction.ApproveAsGuest,
        ["decline"] = AccessRequestAction.Decline,
        ["declineAndBlock"] = AccessRequestAction.DeclineAndBlock,
    };

    /// <summary>Reads an admin's decision from its word.</summary>
    /// <param name="word">The word of the request body.</param>
    /// <returns>The action, or null when the word is none of them.</returns>
    public static AccessRequestAction? ActionOf(string? word) =>
        word is not null && Actions.TryGetValue(word, out var action) ? action : null;

    /// <summary>Runs one call of the service and turns its refusals into a status and a body.</summary>
    /// <typeparam name="T">What the call returns.</typeparam>
    /// <param name="call">The call.</param>
    /// <returns>The status, and the body (null for an empty one).</returns>
    public static async Task<(int Status, object? Body)> RunAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return (StatusCodes.Status200OK, await call());
        }
        catch (AccessRequestsUnavailableException)
        {
            return (StatusCodes.Status404NotFound, null);
        }
        catch (UnauthorizedAccessException)
        {
            // Signed in is the routes' own rule; what is left is a member who is no admin, or a kiosk tablet.
            return (StatusCodes.Status403Forbidden, new ApiErrorResponse("Only the wall's admins decide who joins."));
        }
        catch (AccessRequestLimitException ex)
        {
            return (StatusCodes.Status429TooManyRequests, new ApiErrorResponse(ex.Message));
        }
        catch (UserFacingException ex)
        {
            var status = ex.Message == WallAccessRequestService.AlreadyDecided ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
            return (status, new ApiErrorResponse(ex.Message));
        }
    }

    /// <summary>The state as the routes send it: the phase as a word.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The answer.</returns>
    public static AccessRequestStateResponse Answer(AccessRequestState state) => new(char.ToLowerInvariant(state.Phase.ToString()[0]) + state.Phase.ToString()[1..], state.Account);
}
