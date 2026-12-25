// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>A saved batch.</summary>
/// <param name="SavedIds">Each added hold's saved id, by its clientId.</param>
/// <param name="Retired">The boulders the deletions retired.</param>
/// <param name="Holds">The panel's live holds after the save.</param>
/// <param name="RestoredBoulders">How many historic boulders marking holds unchanged restored (0 on a resend).</param>
public sealed record DevicePanelHoldBatchResponse(
    IReadOnlyDictionary<Guid, Guid> SavedIds,
    IReadOnlyList<RetiredBoulder> Retired,
    IReadOnlyList<DevicePanelHold> Holds,
    int RestoredBoulders);
