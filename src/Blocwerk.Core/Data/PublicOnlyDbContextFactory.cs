// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Data;

/// <summary>
/// Makes the contexts a reader of public walls gets: no user, no kiosk, stamped <see cref="BlocwerkDbContext.PublicOnly"/>
/// and <see cref="BlocwerkDbContext.AnonymousRequest"/>. Not the default factory: only a public read path asks for it.
/// While the instance switch is off its contexts are also stamped <see cref="BlocwerkDbContext.PublicClosed"/> and read
/// nothing, so no public grant is given and no public document is built.
/// </summary>
public sealed class PublicOnlyDbContextFactory(RootDbContextFactory inner, Access.PublicWallsSwitch publicWalls) : IDbContextFactory<BlocwerkDbContext>
{
    /// <summary>
    /// Gets a value indicating whether the instance switch is off, so every context made here reads nothing: a public
    /// read path can stop before any query.
    /// </summary>
    public bool Closed => !publicWalls.Enabled;

    /// <inheritdoc />
    public BlocwerkDbContext CreateDbContext()
    {
        var context = inner.CreateDbContext();
        context.CurrentUserId = Guid.Empty;
        context.PublicOnly = true;
        context.PublicClosed = !publicWalls.Enabled;
        context.AnonymousRequest = true;
        return context;
    }
}
