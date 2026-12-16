// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The wording and styling of a gallery item's source and size.</summary>
public static class WallGalleryText
{
    public static string SourceLabel(WallGallerySource source) => source switch
    {
        WallGallerySource.Uploaded => "Snapshot",
        WallGallerySource.WallPhoto => "Current photo",
        _ => "Earlier photo",
    };

    public static string SourceClass(WallGallerySource source) => source switch
    {
        WallGallerySource.Uploaded => "uploaded",
        WallGallerySource.WallPhoto => "current",
        _ => "historic",
    };

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0)
        {
            return "unknown size";
        }

        return bytes >= 1024 * 1024
            ? $"{bytes / (1024.0 * 1024.0):0.#} MB"
            : $"{bytes / 1024.0:0} kB";
    }
}
