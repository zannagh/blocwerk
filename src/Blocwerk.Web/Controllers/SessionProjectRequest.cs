// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>Body of <c>PUT /api/v1/me/sessions/{id}/project</c>.</summary>
public sealed class SessionProjectRequest
{
    /// <summary>A boulder of the session's wall, or null for none. The field must be there.</summary>
    [JsonRequired]
    public Guid? BoulderId { get; set; }
}
