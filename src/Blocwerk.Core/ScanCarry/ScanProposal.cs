// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.ScanCarry;

/// <summary>A pair of a scan update that is not linked but asked about.</summary>
/// <param name="OldId">The old hold.</param>
/// <param name="NewId">The photo matcher's pick, shown as the guess.</param>
/// <param name="Reason">What speaks against it.</param>
/// <param name="Confidence">The photo matcher's confidence.</param>
public sealed record ScanProposal(Guid OldId, Guid NewId, ScanReason Reason, double? Confidence);
