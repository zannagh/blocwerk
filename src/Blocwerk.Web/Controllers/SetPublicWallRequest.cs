// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>PUT /api/v1/walls/{wallId}/public</c>.</summary>
public sealed class SetPublicWallRequest
{
    /// <summary>True to make the wall public, false to make it private again.</summary>
    [JsonPropertyName("isPublic")]
    public bool? MakePublic { get; set; }

    /// <summary>Checklist, needed to go public: anyone can read the wall's name, photos, holds and published boulders without an account.</summary>
    public bool? VisitorsSeeTheWall { get; set; }

    /// <summary>Checklist, needed to go public: the owner looked over the wall's photos (no person, face or private room).</summary>
    public bool? PhotosLookedOver { get; set; }

    /// <summary>Checklist, needed to go public: the setters know; a setter is named only if their own account allows it.</summary>
    public bool? SettersAgreed { get; set; }
}
