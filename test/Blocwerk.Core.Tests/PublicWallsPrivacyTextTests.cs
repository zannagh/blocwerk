using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>The sharing setting's explanation is one text (the account page, the app and the privacy page say the same), and the privacy page has its public-walls section.</summary>
public class PublicWallsPrivacyTextTests
{
    private const string Explanation =
        "Off: visitors of a public wall who are not members see you under a made-up name that changes with every visit, "
        + "with a blurred version of your picture, and without your videos or the text of your comments. Where a wall shows "
        + "its leaderboard, your scores on it stay visible under that name. On: they see your name, your profile picture, "
        + "the videos you uploaded, your comments and, where the wall shows its leaderboard, your place on it. Members of "
        + "your walls see you as before either way.";

    [Fact]
    public void TheAccountPage_SaysTheAgreedText()
    {
        var page = Normalised(Read("Shared", "ProfilePanes", "ProfilePublicSharing.razor"));

        Assert.Contains(Explanation, page, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePrivacyPage_HasThePublicWallsSection_WithWhatVisitorsSee()
    {
        var page = Normalised(Read("Pages", "Privacy.razor"));

        foreach (var claim in new[]
        {
            "If a wall owner makes a wall public",
            "a made-up name instead of yours",
            "a small blurred version of it",
            "your exact scores under that name",
            "Their number and order stay visible",
            "\"a setter\" instead of your name",
            "someone determined could compare it",
            "Accounts the operator has hidden, suspended accounts and deleted accounts are never shown",
            "It is off until you turn it on",
            "the app asks the server where you stand",
            "Once an admin has decided, the note and the name are deleted",
            "the report keeps a copy of the note, until the account that wrote it is deleted",
            "unless the wall's admins have blocked further requests",
        })
        {
            Assert.Contains(claim, page, StringComparison.Ordinal);
        }
    }

    private static string Normalised(string text) => Regex.Replace(text, @"\s+", " ");

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine([FindRepoRoot(), "src", "Blocwerk.Web", "Components", .. parts]));

    private static string FindRepoRoot([CallerFilePath] string thisFile = "")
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
