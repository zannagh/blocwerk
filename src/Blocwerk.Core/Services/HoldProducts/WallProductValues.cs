// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Moving field values between a shared product and walls' own versions of one.</summary>
internal static class WallProductValues
{
    /// <summary>Writes the fields in <paramref name="which"/> of a wall's version into the shared product.</summary>
    public static void ToShared(WallHoldProduct own, HoldProduct shared, WallProductFields which)
    {
        if (which.HasFlag(WallProductFields.Name))
        {
            shared.Name = own.Name!;
        }

        shared.BuyUrl = which.HasFlag(WallProductFields.BuyUrl) ? own.BuyUrl : shared.BuyUrl;
        if (which.HasFlag(WallProductFields.Image))
        {
            (shared.Image, shared.ImageContentType, shared.ImageSha256) = (own.Image, own.ImageContentType, own.ImageSha256);
        }

        shared.Mounts = which.HasFlag(WallProductFields.Mounts) ? own.Mounts : shared.Mounts;
        shared.SetMembers = which.HasFlag(WallProductFields.SetMembers) ? own.SetMembers : shared.SetMembers;
        shared.Prices = which.HasFlag(WallProductFields.Prices) ? own.Prices : shared.Prices;
    }

    /// <summary>
    /// A waiting proposal is older than what was just taken over: approving it must not bring the old values back.
    /// </summary>
    public static void ToProposal(HoldProduct shared, WallProductFields taken)
    {
        if (shared.ProposalApproval != HoldApproval.Waiting)
        {
            return;
        }

        shared.ProposedName = taken.HasFlag(WallProductFields.Name) ? shared.Name : shared.ProposedName;
        shared.ProposedBuyUrl = taken.HasFlag(WallProductFields.BuyUrl) ? shared.BuyUrl : shared.ProposedBuyUrl;
        if (taken.HasFlag(WallProductFields.Image))
        {
            (shared.ProposedImage, shared.ProposedImageContentType, shared.ProposedImageSha256) =
                (shared.Image, shared.ImageContentType, shared.ImageSha256);
        }

        if (shared.ProposedName == shared.Name && shared.ProposedBuyUrl == shared.BuyUrl && SamePicture(shared.ProposedImage, shared.Image))
        {
            shared.CloseProposal(null);
        }
    }

    /// <summary>
    /// The same after a merge: a value the admin picked replaces the proposal's, a filled gap only where the proposal
    /// had nothing of its own to say.
    /// </summary>
    public static void ToProposalAfterMerge(HoldProduct shared, string? buyUrl, byte[]? image, WallProductFields picked)
    {
        var taken = WallProductFields.None;
        if (shared.BuyUrl != buyUrl && (picked.HasFlag(WallProductFields.BuyUrl) || shared.ProposedBuyUrl == buyUrl))
        {
            taken |= WallProductFields.BuyUrl;
        }

        if (!SamePicture(shared.Image, image) && (picked.HasFlag(WallProductFields.Image) || SamePicture(shared.ProposedImage, image)))
        {
            taken |= WallProductFields.Image;
        }

        if (taken != WallProductFields.None)
        {
            ToProposal(shared, taken);
        }
    }

    /// <summary>Gives <paramref name="into"/> the fields that only <paramref name="from"/> has.</summary>
    public static void Combine(WallHoldProduct from, WallHoldProduct into)
    {
        var missing = from.Changed & ~into.Changed;
        into.Name = missing.HasFlag(WallProductFields.Name) ? from.Name : into.Name;
        into.BuyUrl = missing.HasFlag(WallProductFields.BuyUrl) ? from.BuyUrl : into.BuyUrl;
        if (missing.HasFlag(WallProductFields.Image))
        {
            (into.Image, into.ImageContentType, into.ImageSha256) = (from.Image, from.ImageContentType, from.ImageSha256);
        }

        into.Mounts = missing.HasFlag(WallProductFields.Mounts) ? from.Mounts : into.Mounts;
        into.SetMembers = missing.HasFlag(WallProductFields.SetMembers) ? from.SetMembers : into.SetMembers;
        into.Prices = missing.HasFlag(WallProductFields.Prices) ? from.Prices : into.Prices;
        into.Changed |= missing;
    }

    /// <summary>A field that says what the shared product now says is not the wall's own any more.</summary>
    public static void Prune(WallHoldProduct own, HoldProduct shared)
    {
        Drop(own, WallProductFields.Name, own.Name == shared.Name, () => own.Name = null);
        Drop(own, WallProductFields.BuyUrl, own.BuyUrl == shared.BuyUrl, () => own.BuyUrl = null);
        Drop(own, WallProductFields.Image, SamePicture(own.Image, shared.Image), () => (own.Image, own.ImageContentType, own.ImageSha256) = (null, null, null));
        Drop(own, WallProductFields.Mounts, own.Mounts == shared.Mounts, () => own.Mounts = HoldMounts.None);
        Drop(own, WallProductFields.SetMembers, (own.SetMembers ?? []).SequenceEqual(shared.SetMembers ?? []), () => own.SetMembers = null);
        Drop(own, WallProductFields.Prices, (own.Prices ?? []).SequenceEqual(shared.Prices ?? []), () => own.Prices = null);
    }

    /// <summary>The fields an admin chooses between when two products become one: both say something, and not the same.</summary>
    public static WallProductFields Differences(HoldProduct from, HoldProduct into)
    {
        var differ = WallProductFields.None;
        differ |= from.BuyUrl is not null && into.BuyUrl is not null && from.BuyUrl != into.BuyUrl ? WallProductFields.BuyUrl : 0;
        differ |= from.Image is not null && into.Image is not null && !SamePicture(from.Image, into.Image) ? WallProductFields.Image : 0;
        differ |= from.Mounts != 0 && into.Mounts != 0 && from.Mounts != into.Mounts ? WallProductFields.Mounts : 0;
        differ |= from.SetMembers is { } a && into.SetMembers is { } b && !a.Select(m => m.Name).SequenceEqual(b.Select(m => m.Name))
            ? WallProductFields.SetMembers : 0;
        differ |= from.Prices is { } p && into.Prices is { } q && !p.SequenceEqual(q) ? WallProductFields.Prices : 0;
        return differ;
    }

    /// <summary>The product that stays takes what it lacks from the merged one, and what the admin picked.</summary>
    public static void Merge(HoldProduct from, HoldProduct into, WallProductFields take)
    {
        var picked = take & Differences(from, into);
        into.BuyUrl = picked.HasFlag(WallProductFields.BuyUrl) ? from.BuyUrl : into.BuyUrl ?? from.BuyUrl;
        if (from.Image is not null && (into.Image is null || picked.HasFlag(WallProductFields.Image)))
        {
            (into.Image, into.ImageContentType, into.ImageSha256) = (from.Image, from.ImageContentType, from.ImageSha256);
        }

        into.Mounts = picked.HasFlag(WallProductFields.Mounts) || into.Mounts == HoldMounts.None && from.Mounts != HoldMounts.None
            ? from.Mounts
            : into.Mounts;
        into.SetMembers = picked.HasFlag(WallProductFields.SetMembers) ? KeepingIds(from.SetMembers, into.SetMembers) : into.SetMembers ?? from.SetMembers;
        into.Prices = picked.HasFlag(WallProductFields.Prices) ? from.Prices : into.Prices ?? from.Prices;
    }

    // The names picked, under the kept product's id where it has the name already: a hold that an undo writes back with
    // the kept product's old id still finds it.
    internal static List<HoldSetMember>? KeepingIds(List<HoldSetMember>? picked, List<HoldSetMember>? kept) =>
        picked?.Select(m => kept?.FirstOrDefault(k => string.Equals(k.Name, m.Name, StringComparison.OrdinalIgnoreCase)) is { } same
            ? m with { Id = same.Id }
            : m).ToList();

    private static bool SamePicture(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    private static void Drop(WallHoldProduct own, WallProductFields field, bool same, Action clear)
    {
        if (own.Changed.HasFlag(field) && same)
        {
            own.Changed &= ~field;
            clear();
        }
    }
}
