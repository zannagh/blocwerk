// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// The privacy page says what is kept of two-factor and which mails go out about it. That they do is held by the tests of
/// each change; these hold that people are told, in every place that lists the mails.
/// </summary>
public class SecondFactorPrivacyTextTests
{
    [Theory]
    [InlineData("We show them once and store only a hash of each.")]
    [InlineData("a recovery code was used, new ones were made, or two-factor was switched on or off. We keep only the latest.")]
    [InlineData("a note to your old address when you change it, a note when something happens to your two-factor, and messages to the operator")]
    [InlineData("a note to your old address when you change it, and a note to your confirmed address when two-factor is switched on or off, when a recovery code is used to sign in and when new ones are made, are sent through an SMTP server")]
    public void ThePrivacyPage_Says(string claim)
    {
        var page = Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Privacy.razor");

        Assert.Contains(claim, Regex.Replace(File.ReadAllText(page), @"\s+", " "), StringComparison.Ordinal);
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }
}
