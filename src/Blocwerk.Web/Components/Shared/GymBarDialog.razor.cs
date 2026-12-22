// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Asks before a gym's admin bars whoever something in its sections is by, and does it through <see cref="IGymBarService"/>.</summary>
public partial class GymBarDialog
{
    private bool busy;
    private bool done;
    private string? error;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets what it is about: a comment, a clip or a boulder.</summary>
    [Parameter]
    [EditorRequired]
    public ReportTargetKind Kind { get; set; }

    /// <summary>Gets or sets which one; not needed with <see cref="ReportId"/>.</summary>
    [Parameter]
    public Guid TargetId { get; set; }

    /// <summary>Gets or sets the report it starts from, which still works once the thing itself is deleted.</summary>
    [Parameter]
    public Guid? ReportId { get; set; }

    /// <summary>Gets or sets what happens when the dialog goes away.</summary>
    [Parameter]
    public EventCallback OnClose { get; set; }

    /// <summary>Gets a value indicating whether they are barred now.</summary>
    internal bool Done => done;

    /// <summary>Gets what it was refused with.</summary>
    internal string? Error => error;

    [Inject]
    private IGymBarService Bars { get; set; } = null!;

    [Inject]
    private ILogger<GymBarDialog> Logger { get; set; } = null!;

    private string Did => Kind switch
    {
        ReportTargetKind.Boulder => "added this boulder",
        ReportTargetKind.BetaVideo => "uploaded this video",
        _ => "wrote this comment",
    };

    /// <summary>Bars them.</summary>
    internal async Task BarAsync()
    {
        (busy, error) = (true, null);
        try
        {
            await (ReportId is { } report ? Bars.BarByReportAsync(GymId, report) : Bars.BarAsync(GymId, Kind, TargetId));
            done = true;
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "Nobody was barred", wallId: null);
        }

        busy = false;
    }
}
