// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>The hold's revision, which a client that read the hold sends back to say which state it edited.</summary>
public partial class Hold
{
    /// <summary>
    /// Counts up on every save that changes what the hold editors show (geometry, outline, name, colour, category,
    /// material, hand type, kickboard, review and stacking; see <c>HoldRevision</c>). Bulk updates do not count it.
    /// </summary>
    public int Revision { get; set; }
}
