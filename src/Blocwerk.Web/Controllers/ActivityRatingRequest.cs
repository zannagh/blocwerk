// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/activities/{id}/rating</c>.</summary>
public sealed class ActivityRatingRequest
{
    /// <summary>1 to 5, or null to clear the rating. The field must be there, so an empty body never clears one.</summary>
    [JsonRequired]
    public int? Rating { get; set; }
}
