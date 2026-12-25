// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT /api/v1/walls/{wallId}/in-between-grades</c>.</summary>
public sealed class AllowInBetweenGradesRequest
{
    /// <summary>Whether the wall's boulders can have a grade between two neighbours, such as "6B+/6C".</summary>
    public bool? Allowed { get; set; }
}
