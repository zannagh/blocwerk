// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>Which row an earlier photo is listed by.</summary>
public enum EarlierPhotoKind
{
    /// <summary>A replaced photo of a panel.</summary>
    Panel = 0,

    /// <summary>A photo a reset kept that no panel row has: the wall had a single photo then.</summary>
    Reset = 1,
}
