// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>A new wall's first scan was about to go live by itself, but somebody put something on the wall meanwhile.</summary>
public sealed class WallNoLongerEmptyException()
    : UserFacingException("Something was added to this wall while its scan was processed, so nothing was applied. Check the holds, then apply.");
