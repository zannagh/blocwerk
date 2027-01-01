// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Contracts.Documents;

/// <summary>A 3D shape of a product as the wall shows it.</summary>
/// <param name="SetMember">The hold of the set it is; null for a product that is not a set.</param>
/// <param name="Url">Where the binary glTF is read, by whoever may see the wall (a share link adds its <c>token</c>).</param>
/// <param name="Sha256">The file's hash in lower-case hex: a cached copy with it is still current.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="OwnOfThisWall">True for the wall's own shape, false for the one everybody sees.</param>
public sealed record HoldsDocumentModel(Guid? SetMember, string Url, string Sha256, int Bytes, bool OwnOfThisWall);
