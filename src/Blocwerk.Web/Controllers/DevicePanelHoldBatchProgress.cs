// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>What a hold batch saved so far, step by step: after a failure, a retry sends only what is not in here.</summary>
public sealed class DevicePanelHoldBatchProgress
{
    /// <summary>Each added hold's saved id, by its clientId: rewrite the local ids and never add these again.</summary>
    public Dictionary<Guid, Guid> SavedIds { get; } = [];

    /// <summary>The product each of them was saved with; not part of the answer.</summary>
    [JsonIgnore]
    public Dictionary<Guid, Guid?> Products { get; } = [];

    /// <summary>The holds whose new state was written.</summary>
    public List<Guid> Updated { get; } = [];

    /// <summary>
    /// Updated holds not written: they changed since their <c>expectedRevision</c> and the update would change them. The rest
    /// of the batch went on; the answer is 409 with their current state.
    /// </summary>
    public List<Guid> Stale { get; } = [];

    /// <summary>
    /// Holds left out because of what was sent for them, each with the reason: an added one by its clientId, an updated one
    /// by its id. The rest of the batch went on. Sent again as they are, they are refused again.
    /// </summary>
    public Dictionary<Guid, string> Refused { get; } = [];

    /// <summary>The holds marked changed.</summary>
    public List<Guid> MarkedChanged { get; } = [];

    /// <summary>The holds marked unchanged.</summary>
    public List<Guid> MarkedUnchanged { get; } = [];

    /// <summary>How many historic boulders marking holds unchanged restored.</summary>
    public int RestoredBoulders { get; set; }

    /// <summary>The holds deleted (no longer live holds of the panel).</summary>
    public List<Guid> Deleted { get; } = [];

    /// <summary>Deleted ids that no hold had any more when the batch came: deleted already (a resend), so done.</summary>
    public List<Guid> AlreadyGone { get; } = [];

    /// <summary>The boulders the deletions retired.</summary>
    public List<RetiredBoulder> Retired { get; } = [];
}
