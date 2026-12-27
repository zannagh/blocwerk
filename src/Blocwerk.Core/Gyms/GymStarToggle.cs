// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>The star of a gym as a page sets it: a failure is an answer, never an exception that ends the page.</summary>
public static class GymStarToggle
{
    /// <summary>Stars a gym or takes the star back.</summary>
    /// <param name="preferences">The caller's settings.</param>
    /// <param name="gymId">The gym.</param>
    /// <param name="on">True to star it.</param>
    /// <param name="log">Where a failure is written, if anywhere.</param>
    /// <returns>True when it is saved; false when it is not (a gym hidden meanwhile, a database that did not answer): the star stays as it was.</returns>
    public static async Task<bool> TryAsync(IGymPreferenceService preferences, Guid gymId, bool on, ILogger? log = null)
    {
        try
        {
            await preferences.SetFavouriteAsync(gymId, on);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log?.LogWarning(ex, "The star of gym {GymId} could not be set", gymId);
            return false;
        }
    }
}
