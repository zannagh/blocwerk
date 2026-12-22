// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Xunit.Sdk;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A test that skips itself without Postgres runs in one CI job only, which picks the tests marked Db=Postgres. Without
/// the mark it would run nowhere, and nothing would say so.
/// </summary>
public sealed class PostgresTestsInCiTests
{
    /// <summary>They need more than a server, which CI does not have: a private scan, and a switch for a measurement.</summary>
    private static readonly string[] NotForCi = ["ScanViewerRealDataTests", "FeedSavePathTimingTests"];

    /// <summary>They ask for the server in the test itself, as they also run without it. Everything else takes the attributes.</summary>
    private static readonly string[] AskThemselves =
    [
        "ReOutlineMoveTests", "ScanViewerImportTests", "ScanViewerMigrationTests", "ScanViewerVersionTests", "InsideCarriedHoldServiceTests",
        .. NotForCi,
    ];

    private static readonly List<MethodInfo> Tests = typeof(PostgresTestsInCiTests).Assembly.GetTypes()
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        .Where(m => m.IsDefined(typeof(FactAttribute)))
        .ToList();

    [Fact]
    public void ATestWithAPostgresAttribute_IsMarked()
    {
        var tests = Tests.Where(m => m.IsDefined(typeof(PostgresFactAttribute)) || m.IsDefined(typeof(PostgresTheoryAttribute))).ToList();

        Assert.NotEmpty(tests);
        Assert.Empty(tests.Where(m => !Marked(m)).Select(Name));
    }

    [Fact]
    public void ATheoryWithAPostgresCase_IsMarked()
    {
        var tests = Tests.Where(m => m.GetParameters().Any(p => p.Name == "postgres") && !NotForCi.Contains(m.DeclaringType!.Name)).ToList();

        Assert.NotEmpty(tests);
        Assert.Empty(tests.Where(m => !Marked(m)).Select(Name));
    }

    // Reads the source, for a test that asks for the server in its body and has neither the attribute nor the parameter.
    [Fact]
    public void AFileThatSkipsWithoutPostgres_HasTheMark()
    {
        var folder = Path.Combine(FeedBulkSiteScanner.RepoRoot(), "test", "Blocwerk.Core.Tests");
        var skipping = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !NotForCi.Contains(Path.GetFileNameWithoutExtension(f)))
            .Select(f => (Name: Path.GetFileName(f), Text: File.ReadAllText(f)))
            .Where(f => Regex.IsMatch(f.Text, @"Skip\.If(Not)?\([^;]*PostgresTestDatabase"))
            .ToList();

        Assert.NotEmpty(skipping);
        Assert.Empty(skipping.Where(f => !f.Text.Contains("[Trait(\"Db\", \"Postgres\")]", StringComparison.Ordinal)).Select(f => f.Name));
    }

    // "if (!PostgresTestDatabase.Enabled) return;" counts as passed without a server, so no skip tells that it never ran.
    // Asking for the SkipReason is the same question. The two attributes hand it to xUnit ("Skip = ..."), which does skip.
    [Fact]
    public void OnlyTheKnownFiles_AskForTheServerThemselves()
    {
        var folder = Path.Combine(FeedBulkSiteScanner.RepoRoot(), "test", "Blocwerk.Core.Tests");
        var asking = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"(?<!\bSkip\s*=\s*)PostgresTestDatabase\s*\.\s*(Enabled|SkipReason)\b"))
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .Where(f => f != nameof(PostgresTestsInCiTests));

        Assert.Equal(AskThemselves.Order(StringComparer.Ordinal), asking.Order(StringComparer.Ordinal));
    }

    private static bool Marked(MethodInfo test) =>
        TraitHelper.GetTraits(test).Concat(TraitHelper.GetTraits(test.DeclaringType!)).Contains(new("Db", "Postgres"));

    private static string Name(MethodInfo test) => $"{test.DeclaringType!.Name}.{test.Name}";
}
