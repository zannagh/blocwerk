// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>A confirmed merge: the target, the fields taken from the one that goes, the set names the admin saw lost, and what was shown.</summary>
public sealed record HoldMergeRequest(Guid Into, WallProductFields Take, int ConfirmedLosses, string Seen);
