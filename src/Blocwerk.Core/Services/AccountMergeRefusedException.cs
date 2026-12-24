// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>The two accounts may not be joined. Nothing was changed.</summary>
/// <param name="isProtected">Whether the reason is the other account's password, two-factor or confirmed address.</param>
public sealed class AccountMergeRefusedException(bool isProtected = false) : InvalidOperationException("These accounts cannot be merged.")
{
    /// <summary>Whether the account that would go away has something its owner would have to show first.</summary>
    public bool IsProtected { get; } = isProtected;
}
