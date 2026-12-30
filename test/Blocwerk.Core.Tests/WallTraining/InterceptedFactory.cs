// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Contexts over the harness's database with one interceptor in.</summary>
internal sealed class InterceptedFactory(string connectionString, IInterceptor interceptor) : IDbContextFactory<BlocwerkDbContext>
{
    public BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, interceptor);
}
