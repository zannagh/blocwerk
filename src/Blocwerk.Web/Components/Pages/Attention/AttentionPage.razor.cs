// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Attention;

/// <summary>The one page of what waits for the signed-in person.</summary>
public partial class AttentionPage
{
    private AttentionList? list;
    private string? message;
    private bool busy;

    [Inject]
    private IAttentionService Waiting { get; set; } = null!;

    [Inject]
    private AttentionAnswering Answering { get; set; } = null!;

    [Inject]
    private AttentionCountState Count { get; set; } = null!;

    [Inject]
    private ILogger<AttentionPage> Logger { get; set; } = null!;

    /// <inheritdoc/>
    protected override Task OnInitializedAsync() => LoadAsync();

    // Reports and people on the left, the rest on the right; one column on a phone, in the same order.
    private IEnumerable<IGrouping<AttentionGroup, AttentionEntry>> Groups(bool left) =>
        list!.Entries.GroupBy(e => AttentionGroups.Of(e.Kind)).Where(g => (g.Key <= AttentionGroup.PeopleAsking) == left);

    private async Task AnswerAsync(AttentionReply reply)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            message = await Answering.AnswerAsync(reply);
            Count.Forget();
            await LoadAsync();
        }
        finally
        {
            busy = false;
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            list = await Waiting.ListAsync();
            await Count.TakeAsync(list.Count);
        }
        catch (Exception ex)
        {
            // The page stays, with what it showed before.
            Logger.LogError(ex, "What waits could not be read");
            message = AttentionAnswering.Failed;
            list ??= AttentionList.Empty;
        }
    }
}
