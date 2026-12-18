// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// The per-address budget of reads that take a visitor's path (<see cref="PublicVideoAccess"/>), asked before that path
/// does any work. The web host answers it from the request's address; with no request it does not count.
/// </summary>
public interface IVisitorReadBudget
{
    /// <summary>
    /// Gets the one wall the caller's session belongs to (a kiosk tablet or a visitor-link cookie), whose reads are not
    /// counted; null for everybody else. On any other wall such a session is counted like anybody.
    /// </summary>
    Guid? OwnWallId { get; }

    /// <summary>Takes one read from the caller's budget.</summary>
    /// <returns>False when the budget is used up: the read is then refused with <see cref="VisitorReadLimitedException"/>.</returns>
    bool TryTake();
}
