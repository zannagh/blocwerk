// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// Starts a session with the first climb somebody logs on a (UTC) day, on that climb's wall. Never a second one that day,
/// so a session ended on purpose stays ended; never for a climb logged afterwards, and never on a kiosk tablet. Quiet: the
/// wall's members are only told about sessions somebody started.
/// </summary>
public sealed class SessionAutoStart(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<SessionAutoStart> logger,
    IKioskContext? kiosk = null,
    TimeProvider? clock = null)
{
    /// <summary>A climb older than this was logged afterwards and says nothing about climbing now.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromMinutes(15);

    /// <summary>Never throws: the climb is already saved, and it counts without a session.</summary>
    public async Task OnLoggedAsync(Guid userId, Guid wallId, DateTimeOffset loggedAt)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if (kiosk is { IsKiosk: true } || now - loggedAt > Recent || loggedAt - now > Recent)
        {
            return;
        }

        try
        {
            await StartAsync(userId, wallId, loggedAt < now ? loggedAt : now, now);
        }
        catch (DbUpdateException ex)
        {
            // Also the other one of two devices logging at once: the day's key is unique, so only one start is saved.
            logger.LogInformation(ex, "No session was started for a climb of {UserId}", userId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Starting a session for a climb of {UserId} failed", userId);
        }
    }

    private async Task StartAsync(Guid userId, Guid wallId, DateTimeOffset start, DateTimeOffset now)
    {
        await using var db = await contexts.CreateDbContextAsync();
        db.CurrentUserId = userId;

        var open = await db.ClimbingSessions.Where(s => s.UserId == userId && s.EndedAt == null).ToListAsync();
        foreach (var session in open)
        {
            if (!await SessionClosing.CloseIfExpiredAsync(db, session, now))
            {
                return;
            }
        }

        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var alreadyToday = await db.ClimbingSessions.AnyAsync(s => s.UserId == userId && s.StartedAt >= dayStart);
        if (!alreadyToday)
        {
            db.ClimbingSessions.Add(new ClimbingSession
            {
                UserId = userId,
                WallId = wallId,
                StartedAt = start < dayStart ? dayStart : start,
                ClientRequestId = DayKey(userId, dayStart),
            });
        }

        await db.SaveChangesAsync();
        if (!alreadyToday)
        {
            BlocwerkMetrics.RecordSessionStarted(wallId);
        }
    }

    // One replay key per user and day: the unique index then holds between two devices too.
    private static Guid DayKey(Guid userId, DateTimeOffset dayStart)
    {
        Span<byte> source = stackalloc byte[24];
        userId.TryWriteBytes(source);
        BitConverter.TryWriteBytes(source[16..], dayStart.UtcTicks);
        return new Guid(SHA256.HashData(source).AsSpan(0, 16));
    }
}
