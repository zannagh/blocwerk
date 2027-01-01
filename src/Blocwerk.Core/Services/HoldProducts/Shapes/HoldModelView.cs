// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>A shape as one wall shows it.</summary>
/// <param name="SetMember">The hold of the set, or null.</param>
/// <param name="Sha256">The file's hash as lower-case hex.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="OwnOfThisWall">True for the wall's own shape, false for everybody's.</param>
public sealed record HoldModelView(Guid? SetMember, string Sha256, int Bytes, bool OwnOfThisWall)
{
    /// <summary>Where the shape is read from: under the wall, so that wall's rights decide.</summary>
    public string Url(Guid wallId, Guid productId) => $"/api/v1/walls/{wallId}/hold-products/{productId}/model?v={Sha256}";
}
