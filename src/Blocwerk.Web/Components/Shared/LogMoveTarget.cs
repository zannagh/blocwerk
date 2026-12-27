// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>One of the reader's climbs that <see cref="LogMover"/> is to move.</summary>
/// <param name="Id">The attempt or the climb by grade.</param>
/// <param name="IsAscent">True for a climb by grade, false for a tick on a boulder.</param>
/// <param name="Label">What it is, in words: "send", "flash", "6B climb".</param>
/// <param name="Stored">Its time as stored.</param>
/// <param name="StoredIsWallClock">Whether <paramref name="Stored"/> is a picked clock time.</param>
public sealed record LogMoveTarget(Guid Id, bool IsAscent, string Label, DateTimeOffset Stored, bool StoredIsWallClock);
