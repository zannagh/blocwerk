// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>What a change of a past session did, for the answer and for Undo.</summary>
/// <param name="Session">The session as it is now, with its place and numbers.</param>
/// <param name="FromStart">Its start before.</param>
/// <param name="FromMinutes">Its length before.</param>
/// <param name="Held">How many climbs were after the new end and now sit at it.</param>
/// <param name="Message">One or two sentences for the climber.</param>
public sealed record PastSessionChanged(ClimbingSession Session, DateTimeOffset FromStart, int FromMinutes, int Held, string Message)
{
    /// <summary>Gets a value indicating whether Undo puts everything back exactly: only when no climb was held at the end.</summary>
    public bool CanUndo => Held == 0;
}
