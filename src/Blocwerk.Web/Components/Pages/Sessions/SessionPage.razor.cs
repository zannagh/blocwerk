// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>The live session: how long it runs, today's project, what was logged, and its end.</summary>
public partial class SessionPage
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SoonBefore = TimeSpan.FromHours(1);

    // Another device may end the session: read again every minute.
    private const int TicksPerRefresh = 4;

    private readonly CancellationTokenSource stop = new();
    private List<SessionLoggedBoulder> logged = [];
    private ClimbingSession? session;
    private Guid? endedActivityId;
    private bool loading = true;
    private bool ending;
    private bool showStart;
    private bool showByGrade;
    private bool font = true;
    private string? error;

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private IAttemptService Attempts { get; set; } = null!;

    [Inject]
    private IGymAscentService GymAscents { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<SessionPage> Logger { get; set; } = null!;

    private TimeSpan Duration => DateTimeOffset.UtcNow - (session?.StartedAt ?? DateTimeOffset.UtcNow);

    private string DurationText => Duration.TotalHours >= 1
        ? $"{(int)Duration.TotalHours} h {Duration.Minutes} min"
        : $"{Math.Max(0, Duration.Minutes)} min";

    private bool ClosesSoon => session?.ClosesAt is { } closes && closes - DateTimeOffset.UtcNow < SoonBefore;

    public async ValueTask DisposeAsync()
    {
        SessionState.Changed -= OnChanged;
        await stop.CancelAsync();
        stop.Dispose();
    }

    protected override async Task OnInitializedAsync()
    {
        SessionState.Changed += OnChanged;
        font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        await SessionState.RefreshAsync();
        await ShowAsync();
        loading = false;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            _ = TickAsync(stop.Token);
        }
    }

    private void OnChanged() => _ = InvokeAsync(async () =>
    {
        await ShowAsync();
        StateHasChanged();
    });

    private async Task ShowAsync()
    {
        session = SessionState.Current;
        if (session is not { } live)
        {
            logged = [];
            return;
        }

        try
        {
            logged = live.WallId is { } wallId
                ? SessionLoggedBoulder.From(await Attempts.GetMyAttemptsAsync(wallId), live.StartedAt)
                : SessionLoggedBoulder.FromGym((await GradeClimbsAsync(live.GymId)).Ascents, live.StartedAt);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read what was logged in session {SessionId}", live.Id);

            // The list keeps what it showed; the next change reads it again.
        }
    }

    // In the session's gym; a session in no place shows the climbs logged without a gym.
    private Task<GymAscentPage> GradeClimbsAsync(Guid? gymId) => gymId is null
        ? GymAscents.ListWithoutGymAsync(0, GymService.MaxPageSize)
        : GymAscents.ListMineAsync(gymId, 0, GymService.MaxPageSize);

    private async Task TickAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(Tick);
            for (var i = 1; await timer.WaitForNextTickAsync(ct); i++)
            {
                var refresh = i % TicksPerRefresh == 0 && session is not null;
                await InvokeAsync(refresh ? RefreshQuietlyAsync : RenderAsync);
            }
        }
        catch (OperationCanceledException)
        {
            // Left the page.
        }
    }

    private Task RenderAsync()
    {
        StateHasChanged();
        return Task.CompletedTask;
    }

    private async Task RefreshQuietlyAsync()
    {
        try
        {
            await SessionState.RefreshAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the live session again");

            // The next round reads it again.
        }
    }

    private void SetScale(bool preferFont) => font = preferFont;

    private async Task KeepAsync()
    {
        try
        {
            error = await SessionState.KeepAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not keep session {SessionId} open", session?.Id);
            error = "That was not saved. Please try again.";
        }
    }

    private async Task EndAsync()
    {
        ending = true;
        error = null;
        try
        {
            endedActivityId = await SessionState.FinishAsync();
            if (endedActivityId is null)
            {
                Leave();
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not end session {SessionId}", session?.Id);
            error = "The session was not ended. Please try again.";
        }
        finally
        {
            ending = false;
        }
    }

    private void OpenLogByGrade()
    {
        showStart = false;
        showByGrade = true;
    }

    private void Leave()
    {
        endedActivityId = null;
        Navigation.NavigateTo("/activity");
    }
}
