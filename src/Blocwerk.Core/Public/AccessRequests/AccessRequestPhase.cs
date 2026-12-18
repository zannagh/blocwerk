// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>Where a person stands with a public wall they are not a member of.</summary>
public enum AccessRequestPhase
{
    /// <summary>They may ask to join.</summary>
    CanRequest = 0,

    /// <summary>Their request waits for the wall's admins.</summary>
    Pending = 1,

    /// <summary>
    /// "Not accepted": a request was declined and the cool-down runs, or the wall's admins closed it to this account. The two read
    /// the same, so a decline-and-block is not told apart from a decline.
    /// </summary>
    NotAccepted = 2,

    /// <summary>They are a member of the wall already.</summary>
    AlreadyMember = 3,

    /// <summary>"This wall isn't taking requests right now": the wall has as many open requests as it takes.</summary>
    NotTakingRequests = 4,
}
