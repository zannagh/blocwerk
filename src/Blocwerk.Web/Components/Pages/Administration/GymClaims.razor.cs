// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>The app admins' list of claims on gyms: each to approve (join or take over) or decline.</summary>
public partial class GymClaims
{
    private bool busy;

    /// <summary>Gets the waiting claims, oldest first; null until read.</summary>
    internal IReadOnlyList<GymClaimEntry>? Waiting { get; private set; }

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymClaimService Claims { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => RunAsync(() => Task.CompletedTask);

    /// <summary>Approves as chosen in <paramref name="entry"/>.</summary>
    internal Task ApproveAsync(GymClaimEntry entry) => RunAsync(() => Claims.ApproveAsync(entry.Claim.Id, entry.How));

    /// <summary>Declines with the reason typed in <paramref name="entry"/>.</summary>
    internal Task DeclineAsync(GymClaimEntry entry) => RunAsync(() => Claims.DeclineAsync(entry.Claim.Id, entry.Reason));

    // What is chosen and typed for the other claims stays: only those no longer waiting go, and new ones come in.
    private async Task ReadAsync()
    {
        var known = (Waiting ?? []).ToDictionary(e => e.Claim.Id);
        var entries = new List<GymClaimEntry>();
        foreach (var claim in await Claims.WaitingAsync())
        {
            var entry = known.GetValueOrDefault(claim.Id) ?? new GymClaimEntry(claim);
            entry.Claim = claim;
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
            (Waiting, Error) = ([], "Only the app's admins can see and answer these claims.");
        }
        finally
        {
            busy = false;
        }
    }
}
