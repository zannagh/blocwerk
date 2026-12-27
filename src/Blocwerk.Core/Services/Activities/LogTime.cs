// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>A climb's time as it is stored, so Undo can put back exactly what was there.</summary>
/// <param name="Stored">
/// An instant; or, when <paramref name="IsWallClock"/>, a clock time as somebody picked it, whose date and time are read and
/// whose offset is not.
/// </param>
/// <param name="IsWallClock">Whether <paramref name="Stored"/> is a picked clock time in the climber's zone.</param>
public readonly record struct LogTime(DateTimeOffset Stored, bool IsWallClock);
