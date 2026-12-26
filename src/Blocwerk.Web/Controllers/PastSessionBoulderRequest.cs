// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder of <see cref="PastSessionRequest.Boulders"/>.</summary>
public sealed class PastSessionBoulderRequest
{
    /// <summary>The boulder.</summary>
    public Guid? BoulderId { get; set; }

    /// <summary><c>Attempt</c>, <c>Send</c> or <c>Flash</c>.</summary>
    public string? Type { get; set; }
}
