// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Runs something once, right before the first transaction begins.</summary>
internal sealed class BeforeTransaction(Func<Task> act) : DbTransactionInterceptor
{
    public bool Ran { get; private set; }

    public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
    {
        if (!Ran)
        {
            Ran = true;
            await act();
        }

        return result;
    }
}
