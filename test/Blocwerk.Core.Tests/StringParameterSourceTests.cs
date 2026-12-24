// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>Text="_field"</c> hands a component's string parameter the word "_field" and compiles without a warning; it takes
/// <c>Text="@_field"</c>. Parameters of other types and <c>@bind-Text="_field"</c> need no @.
/// </summary>
public sealed partial class StringParameterSourceTests
{
    [Fact]
    public void NoStringParameter_GetsTheNameOfAField()
    {
        var strings = typeof(Blocwerk.Web.Components.Pages.Profile).Assembly.GetTypes()
            .Where(t => typeof(IComponent).IsAssignableFrom(t))
            .SelectMany(t => t.GetProperties().Where(p => p.PropertyType == typeof(string) && p.GetCustomAttribute<ParameterAttribute>() is not null)
                .Select(p => (Component: t.Name.Split('`')[0], Parameter: p.Name)))
            .ToHashSet();
        var root = FeedBulkSiteScanner.RepoRoot();
        var found = Directory.EnumerateFiles(Path.Combine(root, "src", "Blocwerk.Web", "Components"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => Tag().Matches(File.ReadAllText(file))
                .SelectMany(tag => FieldName().Matches(tag.Groups["attributes"].Value)
                    .Where(a => strings.Contains((tag.Groups["component"].Value, a.Groups["name"].Value)))
                    .Select(a => $"{Path.GetFileName(file)}: <{tag.Groups["component"].Value}{a.Value}>")));

        Assert.NotEmpty(strings);
        Assert.Empty(found);
    }

    [GeneratedRegex("""<(?<component>[A-Z]\w+)(?<attributes>(?:[^>"]|"[^"]*")*)>""")]
    private static partial Regex Tag();

    [GeneratedRegex("""\s(?<name>[A-Z]\w*)="_\w+["]""")]
    private static partial Regex FieldName();
}
