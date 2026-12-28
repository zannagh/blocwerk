// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Claiming a gym the person does not run: a button, a short form, and their own claim with its answer.</summary>
public partial class GymClaimPanel
{
    private bool busy;
    private bool open;
    private IReadOnlyList<GymClaimView> mine = [];

    /// <summary>Gets or sets the gym.</summary>
    [Parameter, EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the gym's name.</summary>
    [Parameter, EditorRequired]
    public string GymName { get; set; } = string.Empty;

    /// <summary>Gets or sets what the person has to do with the gym.</summary>
    internal GymRelation Relation { get; set; } = GymRelation.Staff;

    /// <summary>Gets or sets why they should maintain it.</summary>
    internal string Reason { get; set; } = string.Empty;

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets the claim on this gym that waits, if any.</summary>
    internal GymClaimView? Waiting => mine.FirstOrDefault(c => c.GymId == GymId && c.Status == GymRequestStatus.Pending);

    /// <summary>Gets the latest claim on this gym that was answered, if any.</summary>
    internal GymClaimView? Answered => mine.FirstOrDefault(c => c.GymId == GymId && c.Status is GymRequestStatus.Declined or GymRequestStatus.Approved);

    [Inject]
    private IGymClaimService Claims { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => RunAsync(ReadAsync);

    /// <summary>Sends the claim and closes the form.</summary>
    internal Task SendAsync() => RunAsync(async () =>
    {
        await Claims.ClaimAsync(new GymClaimDraft(GymId, Relation, Reason));
        (open, Reason) = (false, string.Empty);
        await ReadAsync();
    });

    /// <summary>Takes the waiting claim back.</summary>
    internal Task WithdrawAsync() => RunAsync(async () =>
    {
        if (Waiting is { } waiting)
        {
            await Claims.WithdrawAsync(waiting.Id);
        }

        await ReadAsync();
    });

    private async Task ReadAsync() => mine = await Claims.MineAsync();

    // One at a time: a second tap before the button is shown as disabled does nothing.
    private async Task RunAsync(Func<Task> action)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is UserFacingException or TermsNotAcceptedException or KioskRestrictedException)
        {
            Error = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            Error = "This account can't claim gyms.";
        }
        finally
        {
            busy = false;
        }
    }
}
