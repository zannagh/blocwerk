// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public.AccessRequests;

/// <summary>What the requester sees of their own standing with one wall: a phase and nothing about the admins or the members.</summary>
/// <param name="Phase">Where they stand.</param>
public sealed record AccessRequestState(AccessRequestPhase Phase)
{
    /// <summary>Gets what the admins would see of the caller; only where the caller's own standing is read.</summary>
    public AccessRequestAccount? Account { get; init; }
}
