// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Error text is readable in both themes. The sign-in pages asked for "--danger", which no theme defines, and so got the
/// light theme's dark red on the dark theme's dark red box.
/// </summary>
public sealed class ErrorTextColourTests
{
    [Theory]
    [InlineData("wwwroot/css/pages.css", ".oauth-error")]
    [InlineData("Components/Pages/WallTraining/TrainingConfirmPanel.razor.css", ".blocks li")]
    public void ErrorText_TakesTheThemesOwnRed(string file, string selector)
    {
        var rule = Regex.Match(Read(file), $@"(?m)^{Regex.Escape(selector)} \{{([^}}]*)\}}").Groups[1].Value;

        Assert.Matches(@"(^|[\s;])color: var\(--danger-text\);", rule);
    }

    [Fact]
    public void TheThemesRed_IsReadableOnItsBox_InEveryTheme()
    {
        var css = Read("wwwroot/css/app.css");
        var boxes = Colours(css, "--danger-bg");
        var texts = Colours(css, "--danger-text");

        // Light, dark by the system's setting, dark as chosen.
        Assert.Equal(3, boxes.Count);
        Assert.Equal(3, texts.Count);
        Assert.All(boxes.Zip(texts), pair => Assert.True(Contrast(pair.First, pair.Second) >= 4.5, $"{pair.Second} on {pair.First}"));
    }

    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", "Blocwerk.Web", file));

    private static List<string> Colours(string css, string name) =>
        Regex.Matches(css, $"{name}: (#[0-9A-Fa-f]{{6}});").Select(m => m.Groups[1].Value).ToList();

    // The contrast ratio of WCAG 2: 4.5 is the least for text of normal size.
    private static double Contrast(string a, string b)
    {
        var (first, second) = (Luminance(a), Luminance(b));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(string colour)
    {
        double Channel(int start)
        {
            var value = int.Parse(colour.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }
}
