// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The day and length of a past session before it changed: Undo sends them back.</summary>
/// <param name="StartedAt">Its start before.</param>
/// <param name="Minutes">Its length before.</param>
public sealed record PastSessionTimeFrom(DateTimeOffset StartedAt, int Minutes);
