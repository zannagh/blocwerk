// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of <c>POST /api/v1/reports</c>.</summary>
public sealed class DeviceReportRequest
{
    /// <summary>Comment, BetaVideo, GalleryImage, Boulder, Person, AccessRequest (a request to join a wall) or Gym.</summary>
    public string? Kind { get; set; }

    /// <summary>The comment, video, gallery image, boulder, person, request to join or gym.</summary>
    public Guid? TargetId { get; set; }

    /// <summary>The wall; required for a person (a wall the reporter shares with them), else ignored.</summary>
    public Guid? WallId { get; set; }

    /// <summary>Offensive, Sexual, Violence, Spam, PrivateData or Other.</summary>
    public string? Reason { get; set; }

    /// <summary>An optional note of at most 500 characters.</summary>
    public string? Note { get; set; }
}
