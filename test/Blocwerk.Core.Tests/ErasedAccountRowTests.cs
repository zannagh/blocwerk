// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The account row that stays after a deletion. Every column is filled first and must be back at its default afterwards, so a
/// new column turns this red until the deletion clears it or it is named here, and on the privacy page.
/// </summary>
public class ErasedAccountRowTests
{
    /// <summary>What stays: the number, an identifier and a name made from nothing of the person, and the two days.</summary>
    private static readonly string[] Staying =
        [nameof(User.Id), nameof(User.Identifier), nameof(User.DisplayName), nameof(User.CreatedAt), nameof(User.DeletedAt)];

    [Fact]
    public async Task OfTheAccountRow_OnlyTheNamedColumnsStay()
    {
        using var harness = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(harness);
        var unset = new User { Identifier = string.Empty };
        string[] columns;
        await using (var db = harness.CreateContext())
        {
            var row = db.Entry(await db.Users.SingleAsync(u => u.Id == fixture.LeaverId));
            // A home gym can't be set beside the home wall the fixture gives; GymHomeTests covers its erasure.
            var cleared = row.Metadata.GetProperties().Where(p => !Staying.Contains(p.Name) && p.Name != nameof(User.HomeGymId)).ToList();
            foreach (var property in cleared.Where(p => p.Name != nameof(User.HomeWallId)))
            {
                row.Property(property.Name).CurrentValue = Filled(property, property.PropertyInfo!.GetValue(unset));
            }

            await db.SaveChangesAsync();
            columns = [.. cleared.Select(p => p.Name)];
        }

        await using (var db = harness.CreateContext())
        {
            var before = await db.Users.AsNoTracking().SingleAsync(u => u.Id == fixture.LeaverId);
            Assert.All(columns, name => Assert.False(Same(Value(name, before), Value(name, unset)), $"{name} was not filled"));
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        await using var after = harness.CreateContext();
        var left = await after.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == fixture.LeaverId);
        Assert.DoesNotContain(columns, name => !Same(Value(name, left), Value(name, unset)));
        Assert.Equal((PlaceholderIdentity.DeletedIdentifier(left.Id), PlaceholderIdentity.DisplayName), (left.Identifier, left.DisplayName));
    }

    private static object? Value(string name, User user) => typeof(User).GetProperty(name)!.GetValue(user);

    private static bool Same(object? one, object? other) =>
        one is byte[] a && other is byte[] b ? a.SequenceEqual(b) : Equals(one, other);

    private static object Filled(IProperty property, object? unset)
    {
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        return type switch
        {
            _ when type == typeof(string) => "filled",
            _ when type == typeof(bool) => unset is not true,
            _ when type == typeof(int) => Convert.ToInt32(unset) + 7,
            _ when type == typeof(long) => 7L,
            _ when type == typeof(byte[]) => new byte[] { 1, 2, 3 },
            _ when type == typeof(DateTimeOffset) => DateTimeOffset.UtcNow,
            _ when type.IsEnum => Enum.GetValues(type).Cast<object>().First(v => !v.Equals(unset)),
            _ => throw new NotSupportedException($"Say how to fill {property.Name} ({type.Name})"),
        };
    }
}
