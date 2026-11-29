// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Access;

/// <summary>How the model ties an entity type to a wall; what <see cref="EntryWallResolver"/> follows.</summary>
internal static class WallReferences
{
    public const string WallId = "WallId";

    /// <summary>
    /// The foreign keys of <paramref name="type"/> that point towards a wall. Those to a user or to a training activity
    /// never count: neither is part of a wall.
    /// </summary>
    public static IEnumerable<IForeignKey> Of(IEntityType type) =>
        type.GetForeignKeys().Where(k => IsWallBound(k.PrincipalEntityType, [type]));

    /// <summary>True when a row of <paramref name="type"/> can belong to a wall.</summary>
    public static bool Leads(IEntityType type) => IsWallBound(type, []);

    private static bool IsWallBound(IEntityType type, HashSet<IEntityType> seen)
    {
        if (type.ClrType == typeof(User) || type.ClrType == typeof(Activity))
        {
            return false;
        }

        return type.ClrType == typeof(Wall)
               || type.FindProperty(WallId) is not null
               || (seen.Add(type) && type.GetForeignKeys().Any(k => IsWallBound(k.PrincipalEntityType, seen)));
    }
}
