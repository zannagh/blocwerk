// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>The shared product is no longer what the editor read: nothing was written.</summary>
public sealed class SharedProductChangedException()
    : UserFacingException("Somebody else changed this product meanwhile. These are its values now; make your change again.");
