// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Sessions;

/// <summary>Where a climb of a past session goes when the session changes.</summary>
/// <param name="Climb">The climb.</param>
/// <param name="At">Its new instant.</param>
/// <param name="Held">Whether it fell after the new end and sits at it.</param>
internal sealed record ClimbMove(SessionClimb Climb, DateTimeOffset At, bool Held);
