// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Data;

/// <summary>The holds this context edits on a revision the caller named (see <see cref="HoldRevision"/>).</summary>
public partial class BlocwerkDbContext
{
    /// <summary>
    /// Holds whose edit carries an expected revision: a save that loses to a newer revision of one of them is not rebased
    /// and tried again, it fails (the caller answers 409). Every other hold's lost save is rebased like an activity's.
    /// </summary>
    internal HashSet<Guid> HoldsEditedOnRevision { get; } = [];
}
