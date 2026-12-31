// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Mounts as the documents and the app API spell them.</summary>
public static class HoldMountNames
{
    /// <summary>"Screw" and "Bolt", or null for none.</summary>
    public static IReadOnlyList<string>? Of(HoldMounts? mounts) =>
        mounts is null or HoldMounts.None
            ? null
            : [.. new[] { HoldMounts.Screw, HoldMounts.Bolt }.Where(m => mounts.Value.HasFlag(m)).Select(m => m.ToString())];

    /// <summary>The mounts of <paramref name="names"/> (null or empty: null); an unknown name is refused.</summary>
    public static HoldMounts? Parse(IReadOnlyList<string>? names)
    {
        var mounts = HoldMounts.None;
        foreach (var name in names ?? [])
        {
            mounts |= name switch
            {
                nameof(HoldMounts.Screw) => HoldMounts.Screw,
                nameof(HoldMounts.Bolt) => HoldMounts.Bolt,
                _ => throw new UserFacingException("A hold is mounted with Screw, Bolt or both."),
            };
        }

        return mounts == HoldMounts.None ? null : mounts;
    }
}
