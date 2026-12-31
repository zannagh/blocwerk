// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Asking for a gym, with the similar gyms shown first as when one is added, and the person's own suggestions with their
/// answers. Every refusal is the service's own words.
/// </summary>
public partial class GymSuggest
{
    private bool busy;

    /// <summary>Gets or sets the gym's name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the street and number as typed; may stay empty.</summary>
    internal string Street { get; set; } = string.Empty;

    /// <summary>Gets or sets the town as typed.</summary>
    internal string Town { get; set; } = string.Empty;

    /// <summary>Gets or sets the website as typed.</summary>
    internal string Website { get; set; } = string.Empty;

    /// <summary>Gets or sets what the person has to do with the gym.</summary>
    internal GymRelation Relation { get; set; } = GymRelation.Climber;

    /// <summary>Gets or sets why the gym should be added.</summary>
    internal string Reason { get; set; } = string.Empty;

    /// <summary>Gets the gyms with a similar name in the town; null until they were asked for with what is typed now.</summary>
    internal IReadOnlyList<GymView>? Similar { get; private set; }

    /// <summary>Gets a value indicating whether the person could add a gym themselves; true until read.</summary>
    internal bool MayAdd { get; private set; } = true;

    /// <summary>Gets the person's own suggestions.</summary>
    internal IReadOnlyList<GymRequestView> Mine { get; private set; } = [];

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets a value indicating whether everything required is given.</summary>
    internal bool Complete => Name.Trim().Length >= 2 && Town.Trim().Length > 0 && Reason.Trim().Length > 0;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IGymRequestService Requests { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => RunAsync(async () =>
    {
        MayAdd = await Gyms.MayAddAsync();
        await ReadMineAsync();
    });

    /// <summary>Asks for the gyms with a similar name in the town. An answer for a name or town changed meanwhile is dropped.</summary>
    internal Task CheckAsync() => RunAsync(async () =>
    {
        var asked = (Name, Town);
        var similar = await Gyms.SearchAsync(Name, Town);
        Similar = asked == (Name, Town) ? similar : null;
    });

    /// <summary>Sends the suggestion and empties the form.</summary>
    internal Task AskAsync() => RunAsync(async () =>
    {
        var address = Street.Trim().Length == 0 ? Town.Trim() : $"{Street.Trim()}, {Town.Trim()}";
        await Requests.AskAsync(new GymRequestDraft(Name, address, Website, Relation, Reason));
        (Name, Street, Town, Website, Reason, Similar) = (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null);
        await ReadMineAsync();
    });

    /// <summary>Takes one of the person's waiting suggestions back.</summary>
    internal Task WithdrawAsync(Guid requestId) => RunAsync(async () =>
    {
        await Requests.WithdrawAsync(requestId);
        await ReadMineAsync();
    });

    // A changed name or town was not checked yet: the similar gyms are asked for again.
    private void Changed() => (Similar, Error) = (null, null);

    private async Task ReadMineAsync() => Mine = await Requests.MineAsync();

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
            Error = "This account can't suggest gyms.";
        }
        finally
        {
            busy = false;
        }
    }
}
