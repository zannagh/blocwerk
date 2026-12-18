// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>A read on a visitor's path was refused because the caller's per-address budget is used up (a 429).</summary>
public sealed class VisitorReadLimitedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="VisitorReadLimitedException"/> class.</summary>
    public VisitorReadLimitedException()
        : base("Too many requests.")
    {
    }
}
