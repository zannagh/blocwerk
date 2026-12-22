// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>What <see cref="PublicDocumentBuilder"/> reads of a boulder: no creator, no setter, no user id.</summary>
internal sealed record PublicBoulderRow(
    Guid Id,
    string Name,
    string? Grade,
    int Generation,
    bool IsHistoric,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    bool NoMatch,
    bool KickboardFootholdsOn,
    bool HandsFollowFeet,
    string? FootColorOnly,
    string? CustomRule,
    BoulderStyle Styles,
    Guid? ParentBoulderId,
    BoulderHoldType HoldTypes,
    List<string>? LapGrades);
