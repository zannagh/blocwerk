// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <content>
/// Every climb logged by grade here belongs to a session: a grade tapped while none is open in this gym asks for one first.
/// The question hangs on the tap alone, so a session that ends while a grade is picked asks nothing.
/// </content>
public partial class GymPage : IDisposable
{
    private GradeLogger? logger;

    // The grade picked on the pad, as it shows it.
    private string? picked;
    private bool asksSession;

    // Whether the session is read again after a tap: until it is known, nothing can be logged.
    private bool checksSession;

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private ILogger<GymPage> Log { get; set; } = null!;

    private bool IsSessionHere => SessionState.Current is { } open && open.GymId == GymId;

    private Blocwerk.Core.Entities.ClimbingSession? LoggingHere => SessionState.LoggingAt(null, GymId);

    // During a session here Browse leads to this page, so its link to the other gyms stays also where a swipe goes back.
    private string GymsLinkClass => IsSessionHere ? "back-link back-link-keep" : "back-link";

    private bool CanLog => IsSessionHere && !checksSession;

    /// <inheritdoc/>
    public void Dispose() => SessionState.Changed -= OnSessionChanged;

    /// <summary>A grade was picked on the pad, or let go (null).</summary>
    internal async Task PickAsync(string? grade)
    {
        picked = grade;
        if (grade is null)
        {
            return;
        }

        checksSession = true;
        try
        {
            // The phone, the app or an hour without a climb may have ended it, or begun one here.
            await SessionState.RefreshAsync();
        }
        catch (Exception ex)
        {
            // What was known stays; a start asks the server again before it ends anything.
            Log.LogWarning(ex, "Could not read the live session before a climb in gym {GymId}", GymId);
        }
        finally
        {
            checksSession = false;
        }

        asksSession = picked is not null && !IsSessionHere;
    }

    /// <summary>The question was closed without a session: the grade is let go.</summary>
    internal void CloseSessionSheet()
    {
        asksSession = false;
        LetGo();
    }

    /// <inheritdoc/>
    protected override Task OnInitializedAsync()
    {
        SessionState.Changed += OnSessionChanged;
        return SessionState.EnsureLoadedAsync();
    }

    private void OnSessionChanged() => _ = InvokeAsync(async () =>
    {
        await ReadPastAsync();
        if (IsSessionHere)
        {
            // Started by the question, or found: the grade stays picked and can be logged now.
            asksSession = false;
        }
        else if (!asksSession && !checksSession)
        {
            LetGo();
        }

        StateHasChanged();
    });

    private void LetGo()
    {
        picked = null;
        logger?.LetGo();
    }
}
