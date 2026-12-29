// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The filter a person last used in this gym, kept for the next visit.</summary>
public partial class GymMapPart
{
    private async Task<GymFilterMemory?> RememberedAsync()
    {
        try
        {
            return await Preferences.FilterAsync(GymId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.LogWarning(ex, "The remembered filter of gym {GymId} could not be read", GymId);
            return null;
        }
    }

    // What was kept, as the address would have said it.
    private static Func<string, string?> Remembered(GymFilterMemory kept) => name => name switch
    {
        "color" => kept.Colors.Count > 0 ? string.Join(',', kept.Colors) : null,
        "from" => kept.From,
        "to" => kept.To,
        "like" => kept.Like,
        _ => null,
    };

    // One save at a time, each of the filter as it is when its turn comes: quick changes neither overtake each other nor lose the last one.
    private readonly SemaphoreSlim saving = new(1, 1);
    private GymMapFilter latest = GymMapFilter.None;

    // Clearing the filter deletes what was kept. A failure to keep it never gets in the way of the map.
    private async Task RememberAsync(GymMapFilter now)
    {
        latest = now;
        await saving.WaitAsync();
        try
        {
            var current = latest;
            await Preferences.SaveFilterAsync(
                GymId,
                current.IsSet ? new GymFilterMemory([.. current.Colors], grades.Kept(current.From), grades.Kept(current.To), current.Like?.Slug) : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.LogWarning(ex, "The filter of gym {GymId} could not be kept", GymId);
        }
        finally
        {
            saving.Release();
        }
    }
}
