// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every table of the EF model is either emptied by <c>tools/staging/anonymise.sql</c> or listed in
/// <c>tools/staging/kept-columns.txt</c>, and every column that can carry personal data is either set by the script or
/// named there. A new table or column fails here until someone decides which it is.
/// </summary>
public class StagingColumnCoverageTests
{
    /// <summary>Column types that hold no content of their own; anything else has to be decided on.</summary>
    private static readonly string[] PlainTypes =
        ["uuid", "integer", "bigint", "smallint", "boolean", "double precision", "real", "numeric", "timestamp with time zone", "date", "interval"];

    /// <summary>Tables where numbers and dates are personal data too (the account, Apple Health).</summary>
    private static readonly string[] EveryColumnTables = ["Users", "Activities"];

    [Fact]
    public void EveryTableAndContentColumn_IsScrubbedOrKeptOnPurpose()
    {
        var script = File.ReadAllText(StagingFiles.Path("anonymise.sql"));
        var deleted = Regex.Matches(script, @"^DELETE FROM ""(\w+)"";", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();
        var set = SetColumns(script);
        var kept = KeptColumns();
        var model = ModelColumns();
        var problems = new List<string>();

        foreach (var (table, columns) in model.Where(t => !deleted.Contains(t.Key)))
        {
            if (!kept.TryGetValue(table, out var listed))
            {
                problems.Add($"{table}: new table; delete it in anonymise.sql or add it to kept-columns.txt");
                continue;
            }

            var scrubbed = set.GetValueOrDefault(table) ?? [];
            problems.AddRange(columns.Where(c => !scrubbed.Contains(c) && !listed.Contains(c))
                .Select(c => $"{table}.{c}: neither set by anonymise.sql nor listed in kept-columns.txt"));
            problems.AddRange(listed.Where(c => !columns.Contains(c) || scrubbed.Contains(c))
                .Select(c => $"{table}.{c}: stale entry in kept-columns.txt"));
        }

        problems.AddRange(kept.Keys.Where(t => !model.ContainsKey(t) || deleted.Contains(t))
            .Select(t => $"{t}: stale line in kept-columns.txt"));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static Dictionary<string, HashSet<string>> SetColumns(string script) =>
        Regex.Matches(script, @"^UPDATE ""(\w+)""\s+SET\s(.*?)(?:\sWHERE\s|;)", RegexOptions.Multiline | RegexOptions.Singleline)
            .GroupBy(m => m.Groups[1].Value)
            .ToDictionary(
                g => g.Key,
                g => g.SelectMany(m => Regex.Matches(m.Groups[2].Value, @"(?:\A|,)\s*""(\w+)""\s*="))
                    .Select(m => m.Groups[1].Value)
                    .ToHashSet());

    private static Dictionary<string, HashSet<string>> KeptColumns() =>
        File.ReadLines(StagingFiles.Path("kept-columns.txt"))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(':', 2))
            .ToDictionary(p => p[0], p => p[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet());

    private static Dictionary<string, HashSet<string>> ModelColumns()
    {
        // The model only: no connection is opened.
        var options = new DbContextOptionsBuilder<BlocwerkDbContext>().UseNpgsql("Host=unused").Options;
        using var db = new BlocwerkDbContext(options);
        return db.Model.GetEntityTypes()
            .GroupBy(e => e.GetTableName()!)
            .ToDictionary(g => g.Key, g => g.SelectMany(e => ContentColumns(g.Key, e)).ToHashSet());
    }

    private static IEnumerable<string> ContentColumns(string table, IEntityType entity)
    {
        var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
        return entity.GetProperties()
            .Where(p => EveryColumnTables.Contains(table) || !PlainTypes.Contains(p.GetColumnType()))
            .Select(p => p.GetColumnName(store)!);
    }
}
