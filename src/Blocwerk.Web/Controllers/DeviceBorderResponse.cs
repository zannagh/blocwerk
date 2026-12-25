// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Web.Controllers;

/// <summary>The wall's border.</summary>
/// <param name="PanelId">The live centre panel whose photo the points belong to; null without one.</param>
/// <param name="Points">The corners, 0..1 of that photo; empty without a border.</param>
/// <param name="CanEdit">True when the caller may change it.</param>
public sealed record DeviceBorderResponse(Guid? PanelId, IReadOnlyList<DocumentPoint> Points, bool CanEdit);
