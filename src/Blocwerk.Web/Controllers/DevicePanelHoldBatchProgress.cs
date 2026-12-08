// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>What a hold batch saved so far, step by step: after a failure, a retry sends only what is not in here.</summary>
public sealed class DevicePanelHoldBatchProgress
{
    /// <summary>Each added hold's saved id, by its clientId: rewrite the local ids and never add these again.</summary>
    public Dictionary<Guid, Guid> SavedIds { get; } = [];

    /// <summary>The holds whose new state was written.</summary>
    public List<Guid> Updated { get; } = [];

    /// <summary>The holds marked changed.</summary>
    public List<Guid> MarkedChanged { get; } = [];

    /// <summary>The holds deleted (no longer live holds of the panel).</summary>
    public List<Guid> Deleted { get; } = [];

    /// <summary>Deleted ids that were no live hold of the panel when the batch came: gone already (a resend), so done.</summary>
    public List<Guid> AlreadyGone { get; } = [];

    /// <summary>The boulders the deletions retired.</summary>
    public List<RetiredBoulder> Retired { get; } = [];
}
