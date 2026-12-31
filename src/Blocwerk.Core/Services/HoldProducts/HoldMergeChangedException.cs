// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a merge would do is not what the admin was shown any more: nothing was merged.</summary>
public sealed class HoldMergeChangedException()
    : UserFacingException("Something changed since this was shown. Read it again and confirm.");
