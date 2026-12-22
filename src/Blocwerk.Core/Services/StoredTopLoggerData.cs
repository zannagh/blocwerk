// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What a person still has stored from the former TopLogger import.</summary>
/// <param name="Connection">Whether their connection, with its tokens, is stored.</param>
/// <param name="Climbs">How many climbs it brought.</param>
public sealed record StoredTopLoggerData(bool Connection, int Climbs)
{
    /// <summary>Whether there is something the person can remove.</summary>
    public bool Any => Connection || Climbs > 0;
}
