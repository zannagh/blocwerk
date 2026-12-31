// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Writes a checked <see cref="WallProductEdit"/> into a wall's own version: only what differs from the shared product.</summary>
internal static class WallProductWriter
{
    public static void Apply(WallHoldProduct own, HoldProduct shared, WallProductEdit edit)
    {
        if (edit.Name.HasValue)
        {
            var name = HoldProductNames.Checked(edit.Name.Value, HoldProduct.NameMaxLength, "product", checkWords: false);
            ProhibitedWordList.EnsureAllowedChange(name, own.Name ?? shared.Name);
            var differs = name != shared.Name;
            own.Name = differs ? name : null;
            Mark(own, WallProductFields.Name, differs);
        }

        if (edit.BuyUrl.HasValue)
        {
            var url = HoldProductNames.CheckedUrl(edit.BuyUrl.Value);
            var differs = url != shared.BuyUrl;
            own.BuyUrl = differs ? url : null;
            Mark(own, WallProductFields.BuyUrl, differs);
        }

        if (edit.Image.HasValue)
        {
            var image = edit.Image.Value;
            var (stored, type) = image is null ? (null, null) : ((byte[]?, string?))HoldProductImage.Clean(image);

            // The shared picture sent back as it is, or uploaded once more, is not a picture of the wall's own.
            var differs = image is null ? shared.Image is not null : !IsShared(image, shared) && !IsShared(stored!, shared);
            image = stored;
            (own.Image, own.ImageContentType) = differs ? (image, type) : (null, null);
            own.ImageSha256 = differs ? own.ImageSha256 : null;
            Mark(own, WallProductFields.Image, differs);
        }

        ApplyData(own, shared, edit);
    }

    private static void ApplyData(WallHoldProduct own, HoldProduct shared, WallProductEdit edit)
    {
        if (edit.Mounts.HasValue)
        {
            var mounts = HoldProductChecks.Mounts(edit.Mounts.Value);
            var differs = mounts != shared.Mounts;
            own.Mounts = differs ? mounts : HoldMounts.None;
            Mark(own, WallProductFields.Mounts, differs);
        }

        if (edit.SetMembers.HasValue)
        {
            // Only the set the wall shows now: a name matched against a removed member would hand its id, and the holds still
            // naming it, to a new one.
            var known = (own.Changed.HasFlag(WallProductFields.SetMembers) ? own.SetMembers : shared.SetMembers) ?? [];
            var members = HoldProductChecks.Members(edit.SetMembers.Value, known);
            var differs = !(members ?? []).SequenceEqual(shared.SetMembers ?? []);
            own.SetMembers = differs ? members : null;
            Mark(own, WallProductFields.SetMembers, differs);
        }

        if (edit.Prices.HasValue)
        {
            var prices = HoldProductChecks.Prices(edit.Prices.Value);
            var differs = !(prices ?? []).SequenceEqual(shared.Prices ?? []);
            own.Prices = differs ? prices : null;
            Mark(own, WallProductFields.Prices, differs);
        }
    }

    private static bool IsShared(byte[] image, HoldProduct shared) => shared.Image is not null && image.AsSpan().SequenceEqual(shared.Image);

    // A field that says what the shared product says is not the wall's own any more.
    private static void Mark(WallHoldProduct own, WallProductFields field, bool differs) =>
        own.Changed = differs ? own.Changed | field : own.Changed & ~field;
}
