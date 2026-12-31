// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Which hold of the set a hold is and how it is mounted, against the product as its wall sees it.</summary>
public static class HoldPlaceInProduct
{
    public const string MemberGone = "That hold of the set no longer exists. Reload the page.";

    private const string MountRefused = "This product can't be mounted that way.";

    /// <summary>What a reader is told: a member the set no longer has is none, and a product with one way decides the mount.</summary>
    public static (Guid? Member, HoldMounts? Mount) Effective(HoldProductView? product, Guid? member, HoldMounts? mount)
    {
        if (product is null)
        {
            return (null, null);
        }

        var known = product.SetMembers.Any(m => m.Id == member) ? member : null;
        if (product.Mounts is HoldMounts.Screw or HoldMounts.Bolt)
        {
            return (known, product.Mounts);
        }

        var allowed = product.Mounts == HoldMounts.None ? mount : mount & product.Mounts;
        return (known, allowed == HoldMounts.None ? null : allowed);
    }

    /// <summary>Applies an edit to a tracked hold, whose product is already set. Another product forgets member and mount.</summary>
    internal static async Task WriteAsync(
        BlocwerkDbContext db, Hold hold, bool productChanged, FieldUpdate<Guid?> member, FieldUpdate<HoldMounts?> mount)
    {
        if (productChanged)
        {
            (hold.SetMemberId, hold.Mount) = (null, null);
        }

        var newMember = member.HasValue && member.Value != hold.SetMemberId ? member.Value : null;
        var newMount = mount.HasValue && mount.Value != hold.Mount ? mount.Value : null;
        var product = (newMember is not null || newMount is not null) && hold.HoldProductId is { } id
            ? await HoldProductQueries.ViewAsync(db, id, HoldProductViewer.Public, wallId: hold.WallId)
            : null;

        if (member.HasValue && newMember is null)
        {
            hold.SetMemberId = member.Value;
        }
        else if (newMember is not null)
        {
            // An editor that still holds the other product's member sends it along with the new product: dropped.
            var known = product?.SetMembers.Any(m => m.Id == newMember) == true;
            hold.SetMemberId = known ? newMember : productChanged ? null : throw new UserFacingException(MemberGone);
        }

        if (mount.HasValue && newMount is null)
        {
            hold.Mount = mount.Value;
        }
        else if (newMount is { } way)
        {
            var allowed = product is not null && way != HoldMounts.None
                && (product.Mounts == HoldMounts.None || (way & ~product.Mounts) == 0);
            hold.Mount = allowed ? way : productChanged ? null : throw new UserFacingException(MountRefused);
        }
    }
}
