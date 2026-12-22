// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>The two accounts may not be joined. Nothing was changed.</summary>
public sealed class AccountMergeRefusedException() : InvalidOperationException("These accounts cannot be merged.");
