// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>
/// Moves a pull direction from one panel photo to another. The vector is stored in photo fractions, so on a photo of
/// another aspect the same fractions point another way (45° on a 4:3 photo reads as about 53° on a 3:4 one): it is
/// turned into a pixel direction on the source photo and back into fractions of the target, keeping its length in photo
/// widths. Without both pixel sizes it is copied as it is (the best there is).
/// </summary>
public static class HoldPullConversion
{
    /// <summary>
    /// Writes <paramref name="source"/>'s pull (or that it has none) onto <paramref name="target"/>, converted between their photos.
    /// It is a person's word about the hold, so the target's suggestion ends, as in <see cref="Hold.SetPull"/>.
    /// </summary>
    /// <param name="source">The hold the pull comes from.</param>
    /// <param name="target">The hold it is written to.</param>
    /// <param name="photoSizes">Pixel sizes of panel photos by panel id; may lack either panel.</param>
    public static void CopyPull(Hold source, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        var (dx, dy) = Convert(source.PullDx, source.PullDy, SizeOf(source, photoSizes), SizeOf(target, photoSizes));
        target.PullDx = dx;
        target.PullDy = dy;
        target.DropProposedPull();
    }

    /// <summary>
    /// Writes the direction suggested for <paramref name="source"/> onto <paramref name="target"/>, converted between their
    /// photos like the pull: only for the same hold after a wall update. Linked holds do not hand a suggestion on.
    /// </summary>
    /// <param name="source">The hold before the update.</param>
    /// <param name="target">The hold it became.</param>
    /// <param name="photoSizes">Pixel sizes of panel photos by panel id; may lack either panel.</param>
    public static void CopyProposedPull(Hold source, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        var (dx, dy) = Convert(source.ProposedPullDx, source.ProposedPullDy, SizeOf(source, photoSizes), SizeOf(target, photoSizes));
        (target.ProposedPullDx, target.ProposedPullDy, target.ProposedPullCertainty) = (dx, dy, source.ProposedPullCertainty);
    }

    /// <summary>
    /// Writes <paramref name="source"/>'s squeeze axis onto <paramref name="target"/>, converted between their photos like
    /// the pull, and stored with its one sign (<see cref="Hold.Normalised"/>): a conversion can turn it past vertical.
    /// </summary>
    /// <param name="source">The hold the axis comes from.</param>
    /// <param name="target">The hold it is written to.</param>
    /// <param name="photoSizes">Pixel sizes of panel photos by panel id; may lack either panel.</param>
    public static void CopySqueeze(Hold source, Hold target, IReadOnlyDictionary<Guid, (int Width, int Height)>? photoSizes)
    {
        var (dx, dy) = Convert(source.SqueezeDx, source.SqueezeDy, SizeOf(source, photoSizes), SizeOf(target, photoSizes));
        (target.SqueezeDx, target.SqueezeDy) = Hold.Normalised(dx, dy);
    }

    /// <summary>The pull vector <paramref name="dx"/>, <paramref name="dy"/> of a photo of size <paramref name="from"/>, on a photo of size <paramref name="to"/>.</summary>
    /// <param name="dx">The vector across the source photo, in its widths.</param>
    /// <param name="dy">The vector down the source photo, in its heights.</param>
    /// <param name="from">The source photo's pixel size, if known.</param>
    /// <param name="to">The target photo's pixel size, if known.</param>
    /// <returns>The same direction and length (in photo widths) on the target photo.</returns>
    public static (double? Dx, double? Dy) Convert(double? dx, double? dy, (int Width, int Height)? from, (int Width, int Height)? to)
    {
        if (dx is not { } x || dy is not { } y || from is not { Width: > 0, Height: > 0 } f || to is not { Width: > 0, Height: > 0 } t)
        {
            return (dx, dy);
        }

        var (px, py) = (x * f.Width, y * f.Height);
        var pixels = Math.Sqrt((px * px) + (py * py));
        if (!(pixels > 0))
        {
            return (dx, dy);
        }

        var widths = pixels / f.Width;
        var (ux, uy) = (px / pixels, py / pixels);
        return (ux * widths, uy * widths * t.Width / t.Height);
    }

    private static (int Width, int Height)? SizeOf(Hold hold, IReadOnlyDictionary<Guid, (int Width, int Height)>? sizes) =>
        hold.WallPanelId is { } panel && sizes is not null && sizes.TryGetValue(panel, out var size) ? size : null;
}
