// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>
/// Something a replay would leave behind on the target that its row checks do not report: rows the package never touches
/// that end up on a retired generation, a look-over flag without findings, a 3D model that differs from the source's.
/// Informational: a replay is not refused for it.
/// </summary>
/// <param name="Kind">
/// <c>hold-left-on-old-generation</c>, <c>boulder-on-retired-hold</c>, <c>look-over-without-findings</c>,
/// <c>active-model-differs</c>, <c>active-model-unknown</c>, <c>batches-not-covered</c> or <c>wall-token-difference</c>.
/// </param>
/// <param name="WallId">The wall.</param>
/// <param name="Detail">What happens, in plain words.</param>
/// <param name="Ids">The rows concerned (at most <see cref="ChangeJournalPreflight.MaxIds"/>).</param>
public sealed record ChangeJournalPreflightIssue(string Kind, Guid? WallId, string Detail, IReadOnlyList<string> Ids);
