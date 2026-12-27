using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;

namespace Blocwerk.Web.State;

/// <summary>
/// Per-circuit cache of the user's live climbing session. Components (the tab bar, the activity
/// page) read <see cref="Current"/> and subscribe to <see cref="Changed"/> so the "Session"
/// indicator updates the instant a session is started or ended, without a page reload.
/// </summary>
public sealed class SessionState
{
    private readonly ISessionService sessionService;
    private bool loaded;

    public SessionState(ISessionService sessionService)
    {
        this.sessionService = sessionService;
    }

    /// <summary>The live session, or null when none is open.</summary>
    public ClimbingSession? Current { get; private set; }

    public bool HasActiveSession => Current != null;

    /// <summary>The past session open for logging (the red dot), or null.</summary>
    public ClimbingSession? Logging { get; private set; }

    /// <summary>Raised whenever <see cref="Current"/> changes so subscribers can re-render.</summary>
    public event Action? Changed;

    /// <summary>
    /// Loads the active session once per circuit. Safe to call from every component's init;
    /// the underlying query only runs the first time unless <see cref="RefreshAsync"/> forces it.
    /// </summary>
    public async Task EnsureLoadedAsync()
    {
        if (loaded)
        {
            return;
        }

        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            Current = await sessionService.GetActiveSessionAsync();
            Logging = await sessionService.GetLoggingSessionAsync();
        }
        catch (UnauthorizedAccessException)
        {
            // The layout loads this app-wide, including on anonymous pages where there is no
            // current user. No session is the right answer there, not a crash.
            Current = null;
            Logging = null;
        }

        loaded = true;
        Changed?.Invoke();
    }

    public async Task StartAsync(Guid wallId)
    {
        Current = await sessionService.StartSessionAsync(wallId);
        loaded = true;
        Changed?.Invoke();
    }

    /// <summary>Starts a session in no place, for climbs logged by grade; ends the one that was open.</summary>
    public async Task StartByGradeAsync()
    {
        Current = await sessionService.StartGradeSessionAsync();
        loaded = true;
        Changed?.Invoke();
    }

    /// <summary>
    /// Starts a session in the gym in place of the one the climber was shown (<paramref name="shown"/>, null for none);
    /// false when another is open by now, which is then <see cref="Current"/> and was not ended. The start ends an open
    /// session, so the server is asked first. One that is open in the gym already is kept.
    /// </summary>
    public async Task<bool> StartInGymAsync(Guid gymId, Guid? shown, Guid clientRequestId)
    {
        await RefreshAsync();
        if (Current is { } open && open.GymId == gymId)
        {
            return true;
        }

        if (Current?.Id != shown)
        {
            return false;
        }

        var started = await sessionService.StartGymSessionAsync(gymId, clientRequestId);
        if (started.EndedAt is not null)
        {
            // A repeated request is answered with the session it once started, also when that one is over: a new one then.
            started = await sessionService.StartGymSessionAsync(gymId, Guid.NewGuid());
        }

        Current = started;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Sets (or clears) the live session's project; answers why not when it was refused.</summary>
    public Task<string?> SetProjectAsync(Guid? boulderId) => EditAsync(s => sessionService.SetProjectAsync(s.Id, boulderId));

    /// <summary>"Still climbing"; answers why not when it was refused.</summary>
    public Task<string?> KeepAsync() => EditAsync(s => sessionService.KeepSessionAsync(s.Id, s.GymId));

    /// <summary>Ends the live session and answers the history entry it became, if any.</summary>
    public async Task<Guid?> FinishAsync()
    {
        if (Current is not { } session)
        {
            return null;
        }

        var finished = await sessionService.FinishSessionAsync(session.Id, session.GymId);
        Current = null;
        loaded = true;
        Changed?.Invoke();
        return finished?.ActivityId;
    }

    public async Task EndAsync()
    {
        await sessionService.EndSessionAsync();
        Current = null;
        loaded = true;
        Changed?.Invoke();
    }

    /// <summary>The past session open for logging when it is at this place: a wall, or a gym (for its sections).</summary>
    public ClimbingSession? LoggingAt(Guid? wallId, Guid? gymId) =>
        Logging is { } past && ((wallId is not null && past.WallId == wallId) || (gymId is not null && past.GymId == gymId)) ? past : null;

    /// <summary>Opens a past session for logging; it is the red dot from now on. Refusals come as <see cref="UserFacingException"/>.</summary>
    public async Task<ClimbingSession> OpenPastAsync(Guid? gymId, Guid? wallId, DateTimeOffset start, int minutes, Guid clientRequestId)
    {
        Logging = await sessionService.OpenPastSessionAsync(gymId, wallId, start, minutes, clientRequestId);
        loaded = true;
        Changed?.Invoke();
        return Logging;
    }

    /// <summary>Finishes logging the open past session and answers its history entry, if any.</summary>
    public async Task<Guid?> FinishLoggingAsync()
    {
        if (Logging is not { } past)
        {
            return null;
        }

        var finished = await sessionService.FinishLoggingAsync(past.Id);
        Logging = null;
        Changed?.Invoke();
        return finished?.ActivityId;
    }

    // Refused or gone: another device ended it, or the boulder left the wall. What is true now is read again.
    private async Task<string?> EditAsync(Func<ClimbingSession, Task<SessionEdit>> edit)
    {
        if (Current is not { } session)
        {
            return null;
        }

        var result = await edit(session);
        if (result.Session is not { } changed)
        {
            await RefreshAsync();
            return result.Refusal;
        }

        Current = changed;
        Changed?.Invoke();
        return null;
    }
}
