// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>The caller's starred gyms, for the answers that say whether a gym is one.</summary>
internal static class DeviceGymStars
{
    /// <summary>Gets the caller's starred gyms; none when the caller has no account of their own to star in (a tablet).</summary>
    public static async Task<IReadOnlySet<Guid>> OfAsync(IGymPreferenceService preferences, CancellationToken ct)
    {
        try
        {
            return (await preferences.FavouriteIdsAsync(ct)).ToHashSet();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return new HashSet<Guid>();
        }
    }
}
