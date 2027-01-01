// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>A product view with what the 3D buttons read: its set and the shapes the wall shows.</summary>
public static class ShapedProduct
{
    /// <summary>The product as a document names it.</summary>
    public static HoldsDocumentProduct Of(HoldProductView view, Guid wallId) =>
        new(view.Id, view.Manufacturer, view.Name, view.BuyUrl, view.ImageSha, WallImageSha: view.WallImageSha)
        {
            Set = [.. view.SetMembers.Select(m => new HoldsDocumentSetHold(m.Id, m.Name))],
            Models = [.. view.Models.Select(m => new HoldsDocumentModel(m.SetMember, m.Url(wallId, view.Id), m.Sha256, m.Bytes, m.OwnOfThisWall))],
        };
}
