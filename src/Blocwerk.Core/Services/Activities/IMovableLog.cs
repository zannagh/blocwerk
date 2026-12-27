// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;

namespace Blocwerk.Core.Services.Activities;

/// <summary>A climb that can be moved: a tick on a boulder, or a climb by grade.</summary>
internal interface IMovableLog
{
    /// <summary>Gets the climb's id.</summary>
    Guid Id { get; }

    /// <summary>Gets or sets the activity it is in.</summary>
    Guid? ActivityId { get; set; }

    /// <summary>Gets its time as stored.</summary>
    LogTime Time { get; }

    /// <summary>Gets where it was.</summary>
    LogPlace Place { get; }

    /// <summary>Reads the row again, after its activity was locked.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>When it is read.</returns>
    Task ReloadAsync(CancellationToken ct);

    /// <summary>Refuses a day on which the climb could not have been there.</summary>
    /// <param name="db">The move's context.</param>
    /// <param name="day">The new day, in the climber's zone.</param>
    /// <param name="instant">The new instant.</param>
    /// <param name="zone">The climber's zone.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>When it passed.</returns>
    Task EnsureThereAsync(BlocwerkDbContext db, DateOnly day, DateTimeOffset instant, TimeZoneInfo zone, CancellationToken ct);

    /// <summary>Stores the new time.</summary>
    /// <param name="to">The time as picked or sent.</param>
    /// <param name="instant">The instant it stands for.</param>
    void SetTime(LogTime to, DateTimeOffset instant);
}
