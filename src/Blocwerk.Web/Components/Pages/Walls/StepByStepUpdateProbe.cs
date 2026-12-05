using Blocwerk.Core.Refresh;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// Whether the wall page may offer an open update session as a step-by-step update to continue: only when no open "Update
/// wall" run owns it (<see cref="RefreshSessionOwnership"/>). Never offered on a wall tablet, where the run cannot be read
/// (the refresh service refuses a kiosk) and the step-by-step update is not offered anyway. A failing read only means the
/// session is not offered; it never hides the session itself, so the page's "an update is in progress" notice stays.
/// </summary>
internal static class StepByStepUpdateProbe
{
    /// <summary>Whether <paramref name="openSessionId"/> may be continued as a step-by-step update.</summary>
    /// <param name="openSessionId">The open session, or null when there is none.</param>
    /// <param name="kiosk">Whether the page runs on a wall tablet.</param>
    /// <param name="peekCurrentRun">Reads the wall's current run without side effects.</param>
    /// <param name="onFailure">Told when the run could not be read.</param>
    /// <returns>True when the session is a step-by-step one.</returns>
    public static async Task<bool> IsStepByStepAsync(
        Guid? openSessionId, bool kiosk, Func<Task<WallRefreshView?>> peekCurrentRun, Action<Exception>? onFailure = null)
    {
        if (openSessionId is not { } sessionId || kiosk)
        {
            return false;
        }

        try
        {
            return !RefreshSessionOwnership.Owns(await peekCurrentRun(), sessionId);
        }
        catch (Exception ex)
        {
            onFailure?.Invoke(ex);
            return false;
        }
    }
}
