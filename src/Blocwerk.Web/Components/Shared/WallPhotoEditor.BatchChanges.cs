// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What one save of the wall editor hands to its page.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// One save's worth of editor state. <paramref name="MarkedChanged"/> is the deliberate
    /// "this physical hold was swapped / turned / re-set" verdict, kept apart from
    /// <paramref name="Updated"/> on purpose: moving or resizing a circle only corrects where we
    /// think a hold IS, and must not retire the boulders that use it.
    /// </summary>
    public record BatchChanges(List<Hold> Added, List<Hold> Updated, List<Guid> Deleted, List<Guid> MarkedChanged)
    {
        /// <summary>
        /// The <see cref="Updated"/> holds whose outline was reset to a plain circle. Their null
        /// <c>ShapePoints</c> means "erase the outline", not "leave it alone".
        /// </summary>
        public IReadOnlySet<Guid> ResetToCircle { get; init; } = new HashSet<Guid>();

        /// <summary>
        /// The <see cref="Updated"/> and <see cref="Added"/> holds that were put on another hold or taken off one here: only
        /// for those <c>StackedOnHoldId</c> is to be written (its base may be an <see cref="Added"/> hold).
        /// </summary>
        public IReadOnlySet<Guid> Restacked { get; init; } = new HashSet<Guid>();

        /// <summary>
        /// For <see cref="MarkedChanged"/> holds, what was set on them here: written again after the mark, as the first one forgets it.
        /// </summary>
        internal IReadOnlyDictionary<Guid, HoldEdit> AfterMark { get; init; } = new Dictionary<Guid, HoldEdit>();

        /// <summary>
        /// The holds as they were before what was changed here, by id. A host then writes only what differs from that, so
        /// an editor that is behind does not write over what was saved meanwhile. A hold without one is written whole.
        /// </summary>
        internal IReadOnlyDictionary<Guid, Hold> Before { get; init; } = new Dictionary<Guid, Hold>();

        /// <summary>For <see cref="Updated"/> holds, the fields set by hand here: sent also when <see cref="Before"/> has the same.</summary>
        internal IReadOnlyDictionary<Guid, HashSet<string>> Chosen { get; init; } = new Dictionary<Guid, HashSet<string>>();

        /// <summary>
        /// Set by a host that did not save the batch (Wall Training: saved meanwhile elsewhere, or refused). The editor
        /// then keeps every change pending, and the pre-deploy flush reports it as not saved. Wall hosts never set it.
        /// </summary>
        public bool Rejected { get; set; }

        /// <summary>Set by a wall host: what was saved, what was gone and what stays to be saved. Null means all was saved.</summary>
        internal HoldBatchOutcome? Outcome { get; set; }

        /// <summary>The names of the named holds in the batch, the deleted ones too.</summary>
        internal IReadOnlyDictionary<Guid, string> Names { get; init; } = new Dictionary<Guid, string>();
    }
}
