// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>Logs climbs by grade, in a gym or in none, for the live session or for one added afterwards.</summary>
public partial class GradeLogger
{
    private const string NotSaved = "That was not saved. Please try again.";

    private GymAscent? last;
    private (GradeTick Tick, Guid Key)? unsaved;
    private GradePad? pad;
    private bool font = true;
    private bool scaleRead;
    private bool saving;
    private string? error;

    /// <summary>The gym the climbs are in; null for climbs without a gym.</summary>
    [Parameter]
    public Guid? GymId { get; set; }

    /// <summary>The session added afterwards the climbs belong to; null while climbing now.</summary>
    [Parameter]
    public Guid? SessionId { get; set; }

    /// <summary>False while there is no session for the climb: a grade can be picked, not logged.</summary>
    [Parameter]
    public bool CanLog { get; set; } = true;

    /// <summary>A grade that is picked from the start, in the climber's scale.</summary>
    [Parameter]
    public string? StartWith { get; set; }

    /// <summary>A grade was picked, or let go (null).</summary>
    [Parameter]
    public EventCallback<string?> OnPick { get; set; }

    /// <summary>A climb was logged.</summary>
    [Parameter]
    public EventCallback<GymAscent> OnLogged { get; set; }

    /// <summary>The climb logged last was taken back.</summary>
    [Parameter]
    public EventCallback<GymAscent> OnUndone { get; set; }

    /// <summary>The scale was switched; true for Fontainebleau.</summary>
    [Parameter]
    public EventCallback<bool> OnScale { get; set; }

    [Inject]
    private IGymAscentService Ascents { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    /// <summary>Lets the picked grade go.</summary>
    public void LetGo() => pad?.LetGo();

    /// <summary>Saves one tap.</summary>
    internal Task LogAsync(GradeTick tick) => SaveAsync(async () =>
    {
        // The same tap again after a failed save keeps its key: had it arrived after all, it is not logged twice.
        var key = unsaved is { } failed && failed.Tick == tick ? failed.Key : Guid.NewGuid();
        unsaved = (tick, key);
        last = await Ascents.LogAsync(GymId, tick.Grade, tick.Type, clientRequestId: key, sessionId: SessionId);
        unsaved = null;
        await OnLogged.InvokeAsync(last);
    });

    /// <summary>Takes the climb logged last back.</summary>
    internal Task UndoAsync() => SaveAsync(async () =>
    {
        if (last is { } climb)
        {
            await Ascents.DeleteMineAsync(null, climb.Id);
            last = null;
            await OnUndone.InvokeAsync(climb);
        }
    });

    protected override async Task OnInitializedAsync()
    {
        font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        scaleRead = true;
    }

    private Task SaveScaleAsync(bool preferFont) => SaveAsync(async () =>
    {
        font = preferFont;
        await CurrentUser.SetPreferFontGradesAsync(preferFont);
        await OnScale.InvokeAsync(preferFont);
    });

    private async Task SaveAsync(Func<Task> save)
    {
        // The disabled buttons reach the phone a round trip late: a second tap in that time is no second climb.
        if (saving)
        {
            return;
        }

        saving = true;
        error = null;
        try
        {
            await save();
        }
        catch (Exception ex)
        {
            error = ex is UserFacingException ? ex.Message : NotSaved;
        }
        finally
        {
            saving = false;
        }
    }
}
