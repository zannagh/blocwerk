// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Blocwerk.Core.Data;

/// <summary>
/// Hidden accounts (<see cref="Access.HiddenAccountList"/>) on the data side. A named query filter leaves their rows out
/// of everything a person logs or writes (ticks, comments, beta clips, ratings, grade proposals and votes, setter credits,
/// sessions, activity entries), for every viewer but themselves, so each list, count and average made from these tables
/// follows without its own check. <c>WallMember</c> is NOT filtered, because authorization reads it: the places that list
/// people ask <see cref="WithoutHidden"/>. Note that a bare <c>IgnoreQueryFilters()</c> lifts this filter too.
/// </summary>
public partial class BlocwerkDbContext
{
    /// <summary>The query filter's name.</summary>
    public const string HiddenAccountsFilter = "HiddenAccounts";

    /// <summary>The hidden accounts' user ids; set by the context factory.</summary>
    public Guid[] HiddenAccountIds { get; set; } = [];

    /// <summary>Set by the few jobs that must handle every row: encoding clips, erasing or merging accounts.</summary>
    internal bool ShowHiddenAccounts { get; set; }

    /// <summary>True when this context hides nobody.</summary>
    public bool HidesNobody => ShowHiddenAccounts || HiddenAccountIds.Length == 0;

    /// <summary>The session's user for the filter, or empty.</summary>
    public Guid ActingUserId => ActingUser?.Id ?? Guid.Empty;

    /// <summary>The users this context hides from its viewer.</summary>
    public IQueryable<Guid> HiddenUserIds() =>
        Users.Where(u => !HidesNobody
                         && u.Id != CurrentUserId && u.Id != ActingUserId
                         && HiddenAccountIds.Contains(u.Id))
            .Select(u => u.Id);

    /// <summary><paramref name="members"/> without the ones hidden from this context's viewer.</summary>
    public IQueryable<WallMember> WithoutHidden(IQueryable<WallMember> members)
    {
        if (HidesNobody)
        {
            return members;
        }

        var hidden = HiddenUserIds();
        return members.Where(m => !hidden.Contains(m.UserId));
    }

    /// <summary>True when the user is on the hidden list, whoever asks.</summary>
    public bool IsListedAsHidden(Guid userId) => HiddenAccountIds.Contains(userId);

    /// <summary>True when <paramref name="user"/> is hidden from this context's viewer.</summary>
    public bool IsHiddenFromViewer(User user) =>
        !ShowHiddenAccounts && user.Id != CurrentUserId && user.Id != ActingUserId && IsListedAsHidden(user.Id);

    private void ConfigureHiddenAccounts(ModelBuilder modelBuilder)
    {
        Hide<Attempt>(modelBuilder, Shown<Attempt>(a => a.UserId));
        Hide<BoulderComment>(modelBuilder, Shown<BoulderComment>(c => c.UserId));
        Hide<BetaVideo>(modelBuilder, Shown<BetaVideo>(v => v.UploadedByUserId));
        Hide<GradeProposal>(modelBuilder, Shown<GradeProposal>(p => p.ProposedByUserId));
        Hide<GradeDiscussionMessage>(modelBuilder, Shown<GradeDiscussionMessage>(m => m.UserId));
        Hide<GradeVote>(modelBuilder, Shown<GradeVote>(v => v.UserId));
        Hide<BoulderStyleVote>(modelBuilder, Shown<BoulderStyleVote>(v => v.UserId));
        Hide<BoulderRating>(modelBuilder, Shown<BoulderRating>(r => r.UserId));
        Hide<BoulderSetter>(modelBuilder, Shown<BoulderSetter>(s => s.UserId));
        Hide<ClimbingSession>(modelBuilder, Shown<ClimbingSession>(s => s.UserId));

        // Both names: an entry by a hidden account, and one about it ("removed X").
        var author = Shown<ActivityLogEntry>(a => a.UserId);
        var subject = Shown<ActivityLogEntry>(a => a.SubjectUserId ?? Guid.Empty);
        var subjectBody = ReplacingExpressionVisitor.Replace(subject.Parameters[0], author.Parameters[0], subject.Body);
        Hide(modelBuilder, Expression.Lambda<Func<ActivityLogEntry, bool>>(Expression.AndAlso(author.Body, subjectBody), author.Parameters));
    }

    private static void Hide<T>(ModelBuilder modelBuilder, Expression<Func<T, bool>> filter)
        where T : class =>
        modelBuilder.Entity<T>().HasQueryFilter(HiddenAccountsFilter, filter);

    // The one rule, with the row's user id put in. EF reads the context members afresh for every query.
    private Expression<Func<T, bool>> Shown<T>(Expression<Func<T, Guid>> userId)
    {
        Expression<Func<Guid, bool>> rule = id =>
            HidesNobody || id == CurrentUserId || id == ActingUserId || !HiddenAccountIds.Contains(id);
        return Expression.Lambda<Func<T, bool>>(
            ReplacingExpressionVisitor.Replace(rule.Parameters[0], userId.Body, rule.Body),
            userId.Parameters);
    }
}
