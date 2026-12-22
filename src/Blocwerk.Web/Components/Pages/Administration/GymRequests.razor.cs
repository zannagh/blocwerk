// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' list of requests for a gym: each with the similar gyms there are, to edit, approve or decline.</summary>
public partial class GymRequests
{
    private bool busy;

    /// <summary>Gets the waiting requests, oldest first; null until read.</summary>
    internal IReadOnlyList<GymRequestEntry>? Waiting { get; private set; }

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymRequestService Requests { get; set; } = null!;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => RunAsync(() => Task.CompletedTask);

    /// <summary>Adds the gym as it stands in <paramref name="entry"/>.</summary>
    internal Task ApproveAsync(GymRequestEntry entry) => RunAsync(() => Requests.ApproveAsync(entry.Request.Id, entry.Name, entry.Address));

    /// <summary>Declines with the reason typed in <paramref name="entry"/>.</summary>
    internal Task DeclineAsync(GymRequestEntry entry) => RunAsync(() => Requests.DeclineAsync(entry.Request.Id, entry.Reason));

    // What is typed for the other requests stays: only those no longer waiting go, and new ones come in.
    private async Task ReadAsync()
    {
        var known = (Waiting ?? []).ToDictionary(e => e.Request.Id);
        var entries = new List<GymRequestEntry>();
        foreach (var request in await Requests.WaitingAsync())
        {
            var entry = known.GetValueOrDefault(request.Id) ?? new GymRequestEntry(request, await Gyms.SearchAsync(request.Name, null));
            entry.Request = request;
            entries.Add(entry);
        }

        Waiting = entries;
    }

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

            await ReadAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            // The role was lost while the list was open: nothing of it stays on screen.
            (Waiting, Error) = ([], "Only the app's admins can see and answer these requests.");
        }
        finally
        {
            busy = false;
        }
    }
}
