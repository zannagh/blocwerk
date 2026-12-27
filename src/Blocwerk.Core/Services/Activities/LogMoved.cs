// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>What a move did, for the answer and for Undo (which moves the climb back to <see cref="From"/>).</summary>
/// <param name="LogId">The climb.</param>
/// <param name="From">Its time before, as it was stored.</param>
/// <param name="To">Its time now, as it is stored.</param>
/// <param name="ActivityId">The history entry it is in now.</param>
/// <param name="SessionId">The session it joined, if it fell into one.</param>
/// <param name="OldRemoved">Whether the entry it left was empty and removed: Undo does not bring that one back.</param>
/// <param name="Message">One or two sentences for the climber.</param>
public sealed record LogMoved(Guid LogId, LogTime From, LogTime To, Guid ActivityId, Guid? SessionId, bool OldRemoved, string Message);
