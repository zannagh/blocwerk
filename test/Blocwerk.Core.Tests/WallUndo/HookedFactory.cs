// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>Contexts over the scenario's database with an interceptor.</summary>
internal sealed class HookedFactory(UndoScenario s, IInterceptor interceptor) : IDbContextFactory<BlocwerkDbContext>
{
    public BlocwerkDbContext CreateDbContext() => TestDb.Create(s.H.DbContextFactory.ConnectionString, interceptor);
}
