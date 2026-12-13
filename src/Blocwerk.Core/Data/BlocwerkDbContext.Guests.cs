// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;

namespace Blocwerk.Core.Data;

/// <summary>What <see cref="GuestWriteInterceptor"/> reads from the context.</summary>
public partial class BlocwerkDbContext
{
    /// <summary>The session's user, attached by the scoped context factory; null outside a session.</summary>
    public ActingUser? ActingUser { get; set; }

    /// <summary>
    /// Set by the few flows that change a guest's wall rows on purpose: leaving the wall, erasing or merging an
    /// account, and an app admin's moderation (handling a report, removing reported content).
    /// </summary>
    internal bool GuestWritesAllowed { get; set; }
}
