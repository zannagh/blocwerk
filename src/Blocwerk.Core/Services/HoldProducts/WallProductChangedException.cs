// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Somebody else changed the wall's version of a product since it was read: nothing was written.</summary>
public sealed class WallProductChangedException()
    : UserFacingException("Somebody else changed this product on the wall meanwhile. Reload and change it again.");
