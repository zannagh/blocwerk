// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>The accent colours in app.css keep WCAG AA contrast: filled surfaces carry white text, accent text sits on the page.</summary>
public partial class AccentContrastTests
{
    private const double AaText = 4.5;

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Filled_accent_surfaces_carry_their_text_at_AA(string theme)
    {
        var tokens = Tokens(theme);

        Assert.True(Contrast(tokens["--on-accent"], tokens["--accent-fill"]) >= AaText, "on-accent on fill");
        Assert.True(Contrast(tokens["--on-accent"], tokens["--accent-fill-hover"]) >= AaText, "on-accent on fill hover");
    }

    [Theory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Accent_text_and_links_read_on_the_page_and_its_cards(string theme)
    {
        var tokens = Tokens(theme);

        foreach (var surface in new[] { "--bg", "--bg-surface", "--bg-surface-alt" })
        {
            Assert.True(Contrast(tokens["--accent"], tokens[surface]) >= AaText, $"accent on {surface}");
        }
    }

    [Fact]
    public void Light_mode_fill_is_the_accent_itself()
    {
        var light = Tokens("light");

        Assert.Equal(light["--accent"], light["--accent-fill"]);
        Assert.Equal(light["--accent-hover"], light["--accent-fill-hover"]);
    }

    [Fact]
    public void Dark_fill_is_the_deeper_coral()
    {
        Assert.Equal("#d43250", Tokens("dark")["--accent-fill"]);
    }

    // The first :root block is the light theme; the explicit data-theme dark block is the dark one.
    private static Dictionary<string, string> Tokens(string theme)
    {
        var css = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Blocwerk.Web", "wwwroot", "css", "app.css"));
        var start = theme == "dark"
            ? css.IndexOf("[data-theme=\"dark\"] {", StringComparison.Ordinal)
            : css.IndexOf(":root {", StringComparison.Ordinal);
        var block = css[start..css.IndexOf('}', start)];
        return TokenPattern().Matches(block).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.ToLowerInvariant());
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Blocwerk.slnx not found above the test output.");
    }

    private static double Contrast(string a, string b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int at)
        {
            var c = int.Parse(hex.AsSpan(1 + at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(0)) + (0.7152 * Channel(2)) + (0.0722 * Channel(4));
    }

    [GeneratedRegex(@"(--[a-z-]+):\s*(#[0-9a-fA-F]{6})\s*;")]
    private static partial Regex TokenPattern();
}
