// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>The hold's revision, which a client that read the hold sends back to say which state it edited.</summary>
public partial class Hold
{
    /// <summary>
    /// Counts up on every save that changes what the hold editors show (geometry, outline, name, colour, category,
    /// material, hand type, kickboard, review, stacking, pull direction and squeeze axis; see <c>HoldRevision</c>). A bulk update that changes one of
    /// those counts it up itself. It is the hold's concurrency token: a tracked save never lands over a change it did not see.
    /// </summary>
    public int Revision { get; set; }
}
