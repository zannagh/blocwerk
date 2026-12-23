// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/health</c> and <c>PUT /api/v1/me/health/ratings-count</c>.</summary>
public sealed class HealthOptInRequest
{
    /// <summary>Must be there, so an empty body never opts out, which deletes.</summary>
    [JsonRequired]
    public bool Enabled { get; set; }
}
