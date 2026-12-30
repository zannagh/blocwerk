// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Runs something once, after a save read the draft and right before it writes it.</summary>
internal sealed class BeforeDraftUpdate(Func<Task> act) : DbCommandInterceptor
{
    public bool Ran { get; private set; }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (!Ran && command.CommandText.Contains("UPDATE \"TrainingProjects\"", StringComparison.Ordinal))
        {
            Ran = true;
            await act();
        }

        return result;
    }
}
