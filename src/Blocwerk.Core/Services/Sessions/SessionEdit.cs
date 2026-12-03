// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// The answer to a change of one's own live session: the session as it now is, or why it was refused. Neither for an
/// unknown session or someone else's.
/// </summary>
public sealed record SessionEdit(ClimbingSession? Session, string? Refusal = null)
{
    public static readonly SessionEdit NotFound = new(Session: null);

    public static SessionEdit Refused(string message) => new(null, message);
}
