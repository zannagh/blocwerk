// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>The names of a set's holds as the product form offers them, and which id each keeps.</summary>
public static class ProductSetNames
{
    public const int MaxLetters = 26;

    public static IReadOnlyList<string> Of(SetNaming naming, int count, string own) => naming switch
    {
        SetNaming.Numbers => [.. Enumerable.Range(1, count).Select(i => $"{i}/{count}")],
        SetNaming.Letters => [.. Enumerable.Range(0, Math.Min(count, MaxLetters)).Select(i => $"Hold {(char)('A' + i)}")],
        _ => [.. own.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)],
    };

    public static SetNaming NamingOf(IReadOnlyList<string> names) =>
        names.SequenceEqual(Of(SetNaming.Numbers, names.Count, string.Empty)) ? SetNaming.Numbers
        : names.SequenceEqual(Of(SetNaming.Letters, names.Count, string.Empty)) ? SetNaming.Letters
        : SetNaming.Own;

    /// <summary>
    /// The members to send, a new one without an id. Generated names mean a position, so a position keeps its id. Own
    /// names keep the id of the same name; with as many new names as old ones left over, those are renames, in order.
    /// </summary>
    public static IReadOnlyList<HoldSetMember> Members(
        IReadOnlyList<HoldSetMember> existing, SetNaming naming, IReadOnlyList<string> names)
    {
        if (naming != SetNaming.Own)
        {
            return [.. names.Select((n, i) => new HoldSetMember(i < existing.Count ? existing[i].Id : Guid.Empty, n))];
        }

        var left = existing.ToList();
        var ids = names.Select(name =>
        {
            var same = left.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
            if (same is not null)
            {
                left.Remove(same);
            }

            return same?.Id;
        }).ToList();

        var renames = ids.Count(id => id is null) == left.Count;
        var next = 0;
        return [.. names.Select((n, i) => new HoldSetMember(ids[i] ?? (renames ? left[next++].Id : Guid.Empty), n))];
    }
}
