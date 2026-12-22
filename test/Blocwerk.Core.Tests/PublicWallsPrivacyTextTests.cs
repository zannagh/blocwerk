using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

/// <summary>The sharing setting's explanation is one text (the account page, the app and the privacy page say the same), and the privacy page has its public-walls section.</summary>
public class PublicWallsPrivacyTextTests
{
    private const string ScanNotice =
        "Visitors can also open the wall's 3D scan if one is available, and it can show more of the room than the cropped photo.";

    private const string Explanation =
        "Off: visitors of a public wall who are not members see what you set and climbed, and can read the comments you "
        + "write after you have closed our notice that a wall of yours is public, but under a made-up name that changes "
        + "with every visit. Links and names are taken out of your comments where we "
        + "recognise them. Your picture and your videos are not shown, and in the iPhone and iPad app not the text of "
        + "your comments either. Where a wall shows its leaderboard, your scores on it stay visible "
        + "under the made-up name. "
        + "On: they see your name, your profile picture, the videos you uploaded, your comments (also old ones, and those "
        + "you wrote before the wall was public), what you set and climbed "
        + "and, where the wall shows its leaderboard, your place on it. Members of your walls see you as before "
        + "either way. "
        + "Before you switch it on: visitors then know which comments and climbs are yours. If you switch it off again, "
        + "you do not get a made-up name back. Visitors then see none of your comments, nothing you did and no scores of "
        + "yours, and \"a setter\" on your boulders.";

    [Fact]
    public void TheAccountPage_SaysTheAgreedText()
    {
        var page = Normalised(Read("Shared", "ProfilePanes", "ProfilePublicSharing.razor"));

        Assert.Contains(Explanation, page, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSetting_AndThePrivacyPage_SayWhatItMeansInAGymsSections()
    {
        const string setting = "Allow sharing my info in gyms";
        var account = Normalised(Read("Shared", "ProfilePanes", "ProfileGymSharing.razor"));
        var privacy = Normalised(Read("Pages", "Privacy.razor"));

        Assert.Contains($"{setting} </label>", account, StringComparison.Ordinal);
        Assert.Contains(
            "The sections of a gym are open to everybody who is signed in. The setting for public walls does not count there. "
            + "@GymSharingText.Off "
            + "On: they see your name with your comments and videos, also with old ones: videos you uploaded before are then "
            + "shown too. Your profile picture is not shown there either way. The gym's admins and moderators see the same as everybody else. "
            + "Before you switch it on: others then know which comments are yours, and can watch your videos. "
            + "If you switch it off again, you do not get a made-up name back. They then see none of your comments and videos there.",
            account,
            StringComparison.Ordinal);

        Assert.Contains($"<strong>{setting}</strong>", privacy, StringComparison.Ordinal);
        foreach (var claim in new[]
        {
            "It is off until you turn it on, also if you share your info on public walls",
            "We store what you chose, and whether it was ever on",
            "that is everybody who is signed in, not only people you share a wall with",
            "(the default), @GymSharingText.NeverShared",
            "your name stands with your comments and videos there, and with boulders you add",
            "others see none of your comments and videos there",
            "a boulder you add does not say whose it is unless you share your info in gyms",
            "only you see the climbs you log there one by one. They count in your progression, which everybody who shares a wall with you can open",
            "The gym's admins and moderators see the same names as everybody else",
            "Only the administrators of this Blocwerk server can look up whose account a comment comes from",
            "says \"Someone\" in place of your name unless you share your info in gyms",
        })
        {
            Assert.Contains(claim, privacy, StringComparison.Ordinal);
        }

        // Said once, and no longer as something that is still to come.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(privacy, $"<strong>{setting}</strong>"));
        Assert.DoesNotContain("which no gym here has yet", privacy, StringComparison.Ordinal);

        // The rule and what is said of it are one switch.
        Assert.False(SectionNames.ShowsClipsOfWhoDoesNotShare);
        Assert.Equal("Off: they read your comments there under a made-up name, and your videos are not shown.", GymSharingText.Off);
        Assert.Contains("It is another one on every boulder and on every visit", GymSharingText.NeverShared, StringComparison.Ordinal);
        Assert.EndsWith("The beta videos you uploaded there are shown to you alone;", GymSharingText.NeverShared, StringComparison.Ordinal);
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
            "<strong>If you shared your info and stop</strong>", "you do not get a made-up name again",
            "A share link to a public wall leads anyone who is not a member to the page described here",
            "The tablet itself names the setters of all boulders",
            "the climbs you logged since this rule came",
            "the videos you uploaded, your comments (also old ones, and those you wrote before the wall was public)",
            "the names of members who do not share their info, where we recognise them",
            "<strong>the text of your comments</strong>, under that name",
            "Only comments you write after you have closed our notice about it are shown. On the website, that notice tells you when a wall of yours is public",
            "also if you only use the iPhone and iPad app, visitors read none of your comments",
            "The text of comments you wrote before this rule came, or while the wall was not public, is never shown",
            "On a wall's simple page (its address has /public/ in it) and in the iPhone and iPad app such a visitor reads none of your comments",
            "whenever you wrote it and whether or not you closed the notice",
            "a climb only from the next day on",
            "your exact scores are on it under the made-up name",
            "they can give you away",
            "is not shown on these pages until an admin has decided",
            "Their number and order stay visible",
            "\"a setter\" instead of your name", "your made-up name as the setter of boulders you set",
            "somebody determined could follow them from one visit to the next",
            "Accounts the operator has hidden, suspended accounts and deleted accounts are never shown",
            "It is off until you turn it on",
            "Once an admin has decided, the note and the name are deleted",
            "the report keeps a copy of the note, and an e-mail with the note goes to the operator",
            "Deleting your account cannot take back that e-mail",
            "a placeholder comes in one of three widths",
            "The wall's name, description and photos are public",
            "the boulders' names, their custom rules and the days they were created and published",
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
    public void TheMakePublicChecklist_NamesCommentsClimbsAndTheScan_AndTheMadeUpNames()
    {
        Assert.EndsWith(
            "published boulders without an account, and also the comments and what people set and climbed. " + ScanNotice,
            PublicWallPoints.VisitorsSee,
            StringComparison.Ordinal);
        Assert.Contains("everyone else appears under a made-up name, with the text of their comments", PublicWallPoints.MembersKnow, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PublicWallCard.razor")]
    [InlineData("WallCreate.razor")]
    public void BothWaysToAPublicWall_TakeTheSharedPoints_AndHaveNoTextOfTheirOwnForThem(string file)
    {
        var page = Normalised(Read("Pages", "Walls", file));

        Assert.Contains("@PublicWallPoints.VisitorsSee", page, StringComparison.Ordinal);
        Assert.Contains("@PublicWallPoints.MembersKnow", page, StringComparison.Ordinal);
        Assert.DoesNotContain("published boulders", page, StringComparison.Ordinal);
        Assert.DoesNotContain("account allows it", page, StringComparison.Ordinal);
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
