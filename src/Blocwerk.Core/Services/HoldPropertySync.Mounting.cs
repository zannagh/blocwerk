// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>The live-edit propagation of what belongs to the physical hold: its pull direction.</summary>
public static partial class HoldPropertySync
{
    /// <summary>
    /// Copies the pull direction onto a linked twin when the edit changed it, verbatim. The panels of one wall are
    /// photographed nearly head-on, so the direction on one photo is the direction on the other to within a few degrees;
    /// a person who wants it exact on that panel edits it there.
    /// </summary>
    /// <param name="before">The edited hold before the edit.</param>
    /// <param name="edited">The edited hold after it.</param>
    /// <param name="target">The twin.</param>
    /// <returns>Whether the twin changed.</returns>
    public static bool CopyChangedMounting(Hold before, Hold edited, Hold target)
    {
        var pullEdited = before.PullDx != edited.PullDx || before.PullDy != edited.PullDy;
        if (!pullEdited || (target.PullDx == edited.PullDx && target.PullDy == edited.PullDy))
        {
            return false;
        }

        target.PullDx = edited.PullDx;
        target.PullDy = edited.PullDy;
        return true;
    }
}
