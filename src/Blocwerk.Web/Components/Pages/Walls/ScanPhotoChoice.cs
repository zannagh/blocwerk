// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>One photo row of the "Process this scan" panel: whether it is used and the panel it shows.</summary>
public sealed class ScanPhotoChoice
{
    public string File { get; set; } = string.Empty;

    public int? Col { get; set; }

    public int? Row { get; set; }

    public bool Use { get; set; }
}
