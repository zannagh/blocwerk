// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>
/// Hands out the harness's contexts with the session's user attached, as the app's scoped factory does, so the guest
/// guard sees the writer even where a service leaves <see cref="BlocwerkDbContext.CurrentUserId"/> empty.
/// </summary>
internal sealed class SessionUserContextFactory(WallTestHarness h) : IDbContextFactory<BlocwerkDbContext>
{
    public BlocwerkDbContext CreateDbContext()
    {
        var db = h.DbContextFactory.CreateDbContext();
        db.ActingUser = new ActingUser { Id = h.ActingUser.Id };
        return db;
    }
}
