// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>No transaction commits: everything written in it is rolled back.</summary>
internal sealed class FailingCommit : DbTransactionInterceptor
{
    public const string Message = "The commit failed.";

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(Message);
}
