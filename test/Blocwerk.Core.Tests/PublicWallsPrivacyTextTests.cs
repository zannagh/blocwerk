using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests;

/// <summary>The sharing setting's explanation is one text (the account page, the app and the privacy page say the same), and the privacy page has its public-walls section.</summary>
public class PublicWallsPrivacyTextTests
{
    private const string ScanNotice =
        "Visitors can also open the wall's 3D scan if one is available, and it can show more of the room than the cropped photo.";

    private const string Explanation =
        "Off: visitors of a public wall who are not members see you under a made-up name that changes with every visit, "
        + "without your picture, your videos or the text of your comments. Boulders you "
        + "set are credited to \"a setter\". Where a wall shows its leaderboard, your scores on it stay visible under that name. "
        + "On: they see your name, your profile picture, the videos you uploaded, your comments, your name on boulders "
        + "you set and, where the wall shows its leaderboard, your place on it. Members of your walls see you as before "
        + "either way.";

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
            ScanNotice,
            "a made-up name instead of yours",
            "none of your beta videos and not your profile picture",
            "the names of members who do not share their info, where we recognise them",
            "your exact scores under that name",
            "Their number and order stay visible",
            "\"a setter\" instead of your name",
            "someone determined could follow them from one visit to the next",
            "Accounts the operator has hidden, suspended accounts and deleted accounts are never shown",
            "It is off until you turn it on",
            "Once an admin has decided, the note and the name are deleted",
            "the report keeps a copy of the note, and an e-mail with the note goes to the operator",
            "Deleting your account cannot take back that e-mail",
            "a placeholder comes in one of three widths",
            "The wall's name, description and photos are public",
            "the boulders' names, their custom rules and the dates they were created and published",
            "They also see how many days old your account is",
            "Their boulders stay on the wall, credited to \"a setter\"",
            "each time you open one while you are signed in, also a wall you are a member of",
            "The website asks only on the page where you ask to join",
            "unless the wall's admins have blocked further requests",
        })
        {
            Assert.Contains(claim, page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheMakePublicChecklist_ExplainsWhatTheScanCanShow()
    {
        var page = Normalised(Read("Pages", "Walls", "PublicWallCard.razor"));

        Assert.Contains("published boulders without an account. " + ScanNotice, page, StringComparison.Ordinal);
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
