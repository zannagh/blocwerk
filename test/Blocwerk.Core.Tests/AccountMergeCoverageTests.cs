// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every column that names a person has a rule for joining two accounts (<see cref="AccountMergeRules"/>): each foreign key
/// to a user, and each id column named like one. A new table fails here until somebody decided what happens to it.
/// <para>
/// A column without a foreign key is found by its name only ("…UserId", "…ById", "…ActorId"): another name, or an id
/// stored as text, passes unseen. Two such columns can hold a user's id today: <c>ContentReport.TargetId</c> (moved for a
/// report about a person) and <c>WallChange.EntityId</c> (the feed forgets the source).
/// </para>
/// </summary>
public sealed class AccountMergeCoverageTests
{
    [Fact]
    public void EveryColumnThatNamesAPerson_HasARule()
    {
        var missing = PersonColumns().Keys.Where(c => !AccountMergeRules.All.ContainsKey(c)).Order().ToList();
        Assert.True(missing.Count == 0, "Decide what AccountMergeService does with these, and state it in AccountMergeRules: " + string.Join(", ", missing));
    }

    [Fact]
    public void NoRuleIsStale()
    {
        var columns = PersonColumns();
        var stale = AccountMergeRules.All.Keys.Where(c => !columns.ContainsKey(c)).Order().ToList();
        Assert.True(stale.Count == 0, "No such column any more (remove the rule): " + string.Join(", ", stale));
    }

    /// <summary>The source's row goes at the end: what a foreign key ties to it would block that, or go with it.</summary>
    [Fact]
    public void NothingTiedToTheUserRow_IsLeftBehind()
    {
        var left = PersonColumns().Where(c => c.Value && AccountMergeRules.All.TryGetValue(c.Key, out var rule) && rule.StartsWith("left", StringComparison.Ordinal))
            .Select(c => c.Key).ToList();
        Assert.Empty(left);
    }

    /// <summary>The columns, and whether a foreign key ties them to the user row.</summary>
    private static Dictionary<string, bool> PersonColumns()
    {
        using var db = TestDb.Create("Host=unused;Database=unused");
        return db.Model.GetEntityTypes()
            .Where(t => t.ClrType != typeof(User))
            .SelectMany(t => t.GetProperties().Select(p => (Name: $"{t.ClrType.Name}.{p.Name}", Tied: IsTiedToUser(p), Named: IsNamedLikeOne(p))))
            .Where(c => c.Tied || c.Named)
            .DistinctBy(c => c.Name)
            .ToDictionary(c => c.Name, c => c.Tied);
    }

    private static bool IsTiedToUser(IProperty property) =>
        property.GetContainingForeignKeys().Any(fk => fk.PrincipalEntityType.ClrType == typeof(User));

    private static bool IsNamedLikeOne(IProperty property) =>
        (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(Guid)
        && (property.Name.EndsWith("UserId", StringComparison.Ordinal) || property.Name.EndsWith("ById", StringComparison.Ordinal)
            || property.Name.EndsWith("ActorId", StringComparison.Ordinal));
}
