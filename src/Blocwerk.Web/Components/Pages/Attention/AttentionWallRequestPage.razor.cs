// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Allowances;
using Blocwerk.Core.Attention;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Attention;

/// <summary>One request for another wall, with what the list has no room for: the walls the person has.</summary>
public partial class AttentionWallRequestPage
{
    private WallRequestDetail? detail;
    private string? message;
    private bool loaded;
    private bool busy;

    [Parameter]
    public Guid RequestId { get; set; }

    [Inject]
    private IWallAllowanceService Allowances { get; set; } = null!;

    [Inject]
    private AttentionAnswering Answering { get; set; } = null!;

    [Inject]
    private AttentionCountState Count { get; set; } = null!;

    [Inject]
    private ILogger<AttentionWallRequestPage> Logger { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        try
        {
            detail = await Allowances.DetailAsync(RequestId);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            detail = null;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "A wall request could not be read");
            message = AttentionAnswering.Failed;
            detail = null;
        }

        loaded = true;
    }

    private AttentionEntry Entry() => new(AttentionKind.WallRequest, RequestId, detail!.Request.AskedBy ?? string.Empty, detail.Request.CreatedAt, string.Empty)
    {
        Answers = [AttentionAnswer.Approve, AttentionAnswer.Decline],
    };

    private async Task AnswerAsync(AttentionReply reply)
    {
        busy = true;
        message = await Answering.AnswerAsync(reply);
        busy = false;
        Count.Forget();
        await Count.RefreshAsync(force: true);
        if (message is null)
        {
            Navigation.NavigateTo("/attention");
        }
        else
        {
            await OnParametersSetAsync();
        }
    }
}
