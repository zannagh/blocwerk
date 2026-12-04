// <copyright file="LookOverMissingGroup.razor.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>
/// Code-behind of a grouped question. An answer sends exactly the holds the card lists; the server answers those of
/// them that still qualify, and what it left out is said.
/// </summary>
public partial class LookOverMissingGroup
{
    private string? notice;

    [Parameter]
    [EditorRequired]
    public Guid WallId { get; set; }

    [Parameter]
    [EditorRequired]
    public LookOverGroup Group { get; set; } = default!;

    /// <summary>An answer is on its way.</summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>One hold of the group is to be asked about alone.</summary>
    [Parameter]
    public EventCallback<Guid> OnOpen { get; set; }

    /// <summary>The page runs the group's answer like every answer.</summary>
    [Parameter]
    public EventCallback<LookOverAction> OnAct { get; set; }

    [Inject]
    private IWallLookOverService LookOver { get; set; } = default!;

    private int Count => Group.Findings.Count;

    private string Title => Group.Kind == LookOverGroupKind.LookUnchanged ? LookOverCopy.UnchangedTitle(Count) : LookOverCopy.OnOneHoldTitle(Count);

    private string Hint => Group.Kind == LookOverGroupKind.LookUnchanged ? LookOverCopy.UnchangedHint : LookOverCopy.OnOneHoldHint;

    private Guid[] Ids => [.. Group.Findings.Select(f => f.Id)];

    private Task KeepUnchangedAsync() => Act(async ids => LookOverCopy.GroupKept(await LookOver.KeepUnchangedAsync(WallId, ids)));

    private Task KeepOnOneHoldAsync() =>
        Act(async ids => LookOverCopy.GroupKept(await LookOver.SettleAllAsync(WallId, LookOverFindingKind.SameSpot, ids, true)));

    private Task RemoveOnOneHoldAsync() => Act(async ids => LookOverCopy.BulkRemoved(await LookOver.RemoveUnusedAsync(WallId, ids, false)));

    private Task Act(Func<Guid[], Task<string?>> answer)
    {
        var ids = Ids;
        notice = null;
        return OnAct.InvokeAsync(new LookOverAction(null, async () => notice = await answer(ids)));
    }
}
