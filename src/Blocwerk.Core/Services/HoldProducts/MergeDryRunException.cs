// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Carries a merge preview out of the transaction, which rolls back on the way.</summary>
internal sealed class MergeDryRunException(ProductMergePreview preview) : Exception
{
    public ProductMergePreview Preview { get; } = preview;
}
