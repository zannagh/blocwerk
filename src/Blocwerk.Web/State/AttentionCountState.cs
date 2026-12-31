// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Attention;

namespace Blocwerk.Web.State;

/// <summary>
/// How many entries wait for the person of this circuit: read once for the bottom bar and the Profile row together,
/// again after an answer, and else no more often than <see cref="Fresh"/>, across page loads (<see cref="AttentionCountCache"/>).
/// </summary>
public sealed class AttentionCountState(
    IAttentionService attention,
    ICurrentUserService currentUser,
    AttentionCountCache cache,
    ILogger<AttentionCountState> logger,
    IKioskContext? kiosk = null,
    TimeProvider? clock = null)
{
    /// <summary>How long a count stands before it is read again.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(2);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private DateTimeOffset readAt = DateTimeOffset.MinValue;
    private Task? reading;

    /// <summary>Raised when the count changed.</summary>
    public event Action? Changed;

    /// <summary>Gets the last count; 0 before the first read.</summary>
    public int Count { get; private set; }

    /// <summary>Gets a value indicating whether the count has been read at all.</summary>
    public bool Known => readAt != DateTimeOffset.MinValue;

    /// <summary>The count as the badge shows it: nothing above 99 gets longer.</summary>
    public static string Label(int count) => count > 99 ? "99+" : count.ToString();

    /// <summary>Reads the count when the last one is old, or at once with <paramref name="force"/>.</summary>
    public async Task RefreshAsync(bool force = false)
    {
        if (reading is { IsCompleted: false } running)
        {
            await running;
        }

        if (force || time.GetUtcNow() - readAt >= Fresh)
        {
            reading = ReadAsync(force);
            await reading;
        }
    }

    /// <summary>After an answer: no count kept from before it is used again.</summary>
    public void Forget()
    {
        cache.Clear();
        readAt = DateTimeOffset.MinValue;
    }

    /// <summary>Takes a count the hub just read itself, and keeps it for the person's next page.</summary>
    public async Task TakeAsync(int count)
    {
        if (await PersonAsync() is { } userId)
        {
            cache.Keep(userId, count);
        }

        Set(count);
    }

    private void Set(int count)
    {
        var first = !Known;
        readAt = time.GetUtcNow();
        if (first || Count != count)
        {
            Count = count;
            Changed?.Invoke();
        }
    }

    private async Task ReadAsync(bool force)
    {
        try
        {
            if (await PersonAsync() is not { } userId)
            {
                Set(0);
                return;
            }

            if (!force && cache.Find(userId) is { } kept)
            {
                Set(kept);
                return;
            }

            var count = await attention.CountAsync();
            cache.Keep(userId, count);
            Set(count);
        }
        catch (Exception ex)
        {
            // A badge only: whatever goes wrong, the page it stands on must work.
            logger.LogWarning(ex, "Could not count what waits");
        }
    }

    // Whose count may be kept: nobody's on a kiosk tablet or a visitor's link, so none is ever shown there.
    private async Task<Guid?> PersonAsync()
    {
        if (kiosk?.IsKiosk == true || KioskViewing.IsVisitor(kiosk))
        {
            return null;
        }

        try
        {
            return (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
