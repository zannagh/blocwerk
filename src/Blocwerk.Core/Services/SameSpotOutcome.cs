// <copyright file="SameSpotOutcome.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.Services;

/// <summary>What the same-spot rule (<see cref="SameSpotRule"/>) did in one matching.</summary>
/// <param name="Linked">The pairs it added: old holds carried onto the detection on their spot.</param>
/// <param name="Seen">Old holds seen at their spot with no detection there: kept in place without a question.</param>
public sealed record SameSpotOutcome(IReadOnlyList<CarryoverProposal> Linked, IReadOnlyList<Guid> Seen);
