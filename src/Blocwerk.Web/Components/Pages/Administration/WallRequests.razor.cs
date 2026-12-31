// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Allowances;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' list of requests for another home wall: each to allow or to decline with a reason.</summary>
public partial class WallRequests
{
    private bool busy;

    /// <summary>Gets the waiting requests, oldest first; null until read.</summary>
    internal IReadOnlyList<WallRequestView>? Waiting { get; private set; }

    /// <summary>Gets the reasons for declining as typed, by request.</summary>
    internal Dictionary<Guid, string> Reasons { get; } = [];

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IWallAllowanceService Allowances { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => RunAsync(() => Task.CompletedTask);

    /// <summary>Allows one more wall.</summary>
    internal Task ApproveAsync(Guid requestId) => RunAsync(() => Allowances.ApproveAsync(requestId));

    /// <summary>Declines with the reason typed for this request.</summary>
    internal Task DeclineAsync(Guid requestId) => RunAsync(() => Allowances.DeclineAsync(requestId, Reasons.GetValueOrDefault(requestId)));

    private async Task RunAsync(Func<Task> decide)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            try
            {
                await decide();
            }
            catch (UserFacingException ex)
            {
                Error = ex.Message;
            }

            Waiting = await Allowances.WaitingAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            (Waiting, Error) = ([], "Only the app's admins can see and answer these requests.");
        }
        finally
        {
            busy = false;
        }
    }
}
