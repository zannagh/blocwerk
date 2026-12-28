// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Blocwerk.Core.Data;

/// <summary>
/// Blocks between people (<see cref="UserBlock"/>). A named query filter leaves the comments, beta videos and activity
/// entries of everyone the viewer blocked out of the viewer's reads, like <see cref="HiddenAccountsFilter"/> does for
/// hidden accounts. The viewer is the session's user (<see cref="ActingUserId"/>) or the context's
/// <see cref="CurrentUserId"/>. A kiosk tablet and a visitor show the wall to everyone, so nothing is hidden there, and
/// a job that must handle every row (<see cref="ShowHiddenAccounts"/>: erasure, merges, the journal) sees them all.
/// Note that a bare <c>IgnoreQueryFilters()</c> lifts this filter too.
/// </summary>
public partial class BlocwerkDbContext
{
    /// <summary>The query filter's name.</summary>
    public const string BlockedFilter = "Blocked";

    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();

    /// <remarks>One row per pair; gone with either person. The blocked index serves the push recipients' check.</remarks>
    private void ConfigureBlocks(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserBlock>(entity =>
        {
            entity.HasKey(b => new { b.BlockerId, b.BlockedId });
            entity.HasIndex(b => b.BlockedId);

            entity.HasOne(b => b.Blocker)
                .WithMany()
                .HasForeignKey(b => b.BlockerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(b => b.Blocked)
                .WithMany()
                .HasForeignKey(b => b.BlockedId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BoulderComment>().HasQueryFilter(BlockedFilter, NotBlocked<BoulderComment>(c => c.UserId));
        modelBuilder.Entity<GradeDiscussionMessage>().HasQueryFilter(BlockedFilter, NotBlocked<GradeDiscussionMessage>(m => m.UserId));
        modelBuilder.Entity<BetaVideo>().HasQueryFilter(BlockedFilter, NotBlocked<BetaVideo>(v => v.UploadedByUserId));
        modelBuilder.Entity<ActivityLogEntry>().HasQueryFilter(BlockedFilter, NotBlocked<ActivityLogEntry>(a => a.UserId));
    }

    // The one rule, with the row's author put in. EF reads the context members afresh for every query.
    private Expression<Func<T, bool>> NotBlocked<T>(Expression<Func<T, Guid>> authorId)
    {
        Expression<Func<Guid, bool>> rule = id =>
            ShowHiddenAccounts
            || KioskWallId != null
            || !UserBlocks.Any(b => b.BlockedId == id && (b.BlockerId == CurrentUserId || b.BlockerId == ActingUserId));
        return Expression.Lambda<Func<T, bool>>(
            ReplacingExpressionVisitor.Replace(rule.Parameters[0], authorId.Body, rule.Body),
            authorId.Parameters);
    }
}
