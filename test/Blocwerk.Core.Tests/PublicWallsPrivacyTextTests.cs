using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ProfilePanes;

namespace Blocwerk.Core.Tests;

/// <summary>What others see of a person: the account page's cards and the privacy page say the same, and the privacy page has its public-walls section.</summary>
public class PublicWallsPrivacyTextTests
{
    private const string ScanNotice =
        "Visitors can also open the wall's 3D scan if one is available, and it can show more of the room than the cropped photo.";

    /// <summary>The cards and the privacy page call the three answers by the same names.</summary>
    [Fact]
    public void ThePrivacyPage_NamesTheThreeAnswers_ForBothPlaces()
    {
        var privacy = Normalised(Read("Pages", "Privacy.razor"));

        foreach (var answer in Enum.GetValues<ShownAs>())
        {
            Assert.Equal(2, Regex.Count(privacy, $"<strong>with the answer \"{ShownAsText.Label(answer)}\"</strong>", RegexOptions.IgnoreCase));
        }

        Assert.Contains($"under Profile &rarr; Account, \"{ShownAsText.PublicWalls.Title}\"", privacy, StringComparison.Ordinal);
        Assert.Contains($"<strong>\"{ShownAsText.Gyms.Title}\"</strong>", privacy, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCards_SayWhatEachAnswerMeans_AndWhatCannotBeTakenBack()
    {
        foreach (var text in new[] { ShownAsText.PublicWalls, ShownAsText.Gyms })
        {
            Assert.Contains("can’t be taken back", text.Consequence(ShownAs.Nothing), StringComparison.Ordinal);
            Assert.Contains("You can’t go back to a made-up name after that", text.Consequence(ShownAs.Name), StringComparison.Ordinal);
            Assert.Contains("again", text.Consequence(ShownAs.MadeUp), StringComparison.Ordinal);
            Assert.Contains("also old ones", text.Meaning(ShownAs.Name), StringComparison.Ordinal);
        }

        Assert.Contains("comments you write after you have closed our notice", ShownAsText.PublicWalls.MadeUp, StringComparison.Ordinal);
        Assert.Contains("“a setter”", ShownAsText.PublicWalls.Nothing, StringComparison.Ordinal);

        // The rule and what is said of it are one switch.
        Assert.False(SectionNames.ShowsClipsOfWhoDoesNotShare);
        Assert.EndsWith("Your videos are shown to you alone.", ShownAsText.Gyms.MadeUp, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePrivacyPage_SaysWhatTheAnswerMeansInAGymsSections()
    {
        var privacy = Normalised(Read("Pages", "Privacy.razor"));

        foreach (var claim in new[]
        {
            "It is the made-up name until you pick another, whatever you answered for public walls",
            "We store what you chose, and whether it ever was \"My name\"",
            "They can be read by everybody, also without an account: a boulder's name, grade, colour, day, rule and place on the gym's map, and the styles and hold types the gym gives it. Comments, videos, names and climbers' votes on styles and hold types there are for people who are signed in.",
            "(the default), @GymSharingText.NeverShared",
            "your name stands with your comments and videos there, and with boulders you add",
            "others see none of your comments and videos there",
            "others read your comments again, also those you wrote in between",
            "a boulder you add does not say whose it is unless you share your info in gyms",
            "If you tap its place on the gym's map, the place is stored with the boulder and everybody who can see the boulder sees it. It stays when you delete your account",
            "only you see the climbs you log there one by one. They count in your progression, which everybody who shares a wall with you can open",
            "The gym's admins and moderators see the same names as everybody else who is signed in.",
            "Only the administrators of this Blocwerk server can look up whose account a comment comes from",
            "says \"Someone\" in place of your name unless you share your info in gyms",
            "With the answer \"Nothing\" nobody is notified of your comments and videos there. A vote on a grade is still announced, as from \"Someone\"",
        })
        {
            Assert.Contains(claim, privacy, StringComparison.Ordinal);
        }

        // No longer as something that is still to come.
        Assert.DoesNotContain("which no gym here has yet", privacy, StringComparison.Ordinal);
        Assert.Contains("It is another one on every boulder and on every visit", GymSharingText.NeverShared, StringComparison.Ordinal);
        Assert.EndsWith("The beta videos you uploaded there are shown to you alone;", GymSharingText.NeverShared, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePrivacyPage_SaysWhoIsStoredWithAGymsMap()
    {
        var privacy = Normalised(Read("Pages", "Privacy.razor"));

        Assert.Contains(
            "If you change or publish the gym's map, we store that it was you and when. The others who run the gym see it with your name while you help run it. "
                + "If you stop, your name is no longer shown there, but your account number stays stored: with the draft until somebody else changes it, "
                + "and with a version you published until 50 newer ones have pushed it out. Deleting your account removes it from both.",
            privacy,
            StringComparison.Ordinal);
        Assert.Contains(
            "<li>Your roles in gyms, your name on the versions of a gym's map, and the gyms you suggested, with your reasons</li>",
            privacy,
            StringComparison.Ordinal);
    }

    /// <summary>Whoever objects, or takes back a yes, picks "Nothing": nobody has to show their name for a moment first.</summary>
    [Fact]
    public void ThePrivacyPage_NamesNothing_AsTheWayToObjectAndToWithdraw_ForBothPlaces()
    {
        var page = Normalised(Read("Pages", "Privacy.razor"));

        foreach (var claim in new[]
        {
            "You withdraw it by picking \"Nothing\", or with the switch in the app",
            "which you withdraw by picking \"Nothing\"",
            "<strong>pick \"Nothing\"</strong> under Profile &rarr; Account, \"Public walls\"",
            "you can object:</strong> pick \"Nothing\" under Profile &rarr; Account, \"Gyms\"",
        })
        {
            Assert.Contains(claim, page, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("on and off again", page, StringComparison.Ordinal);
        Assert.DoesNotContain("switching the setting off", page, StringComparison.Ordinal);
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
            "Your comments leave no placeholder behind either", "you do not get a made-up name again",
            "If two accounts are joined, \"Nothing\" on either of them counts for the joined one, here and in gyms",
            "A share link to a public wall leads anyone who is not a member to the page described here",
            "The tablet itself names the setters of all boulders",
            "the climbs you logged since this rule came",
            "the videos you uploaded, your comments (also old ones, and those you wrote before the wall was public)",
            "the names of members who do not share their info, where we recognise them",
            "<strong>the text of your comments</strong>, under that name",
            "Only comments you write after you have closed our notice about it are shown. On the website and in the iPhone and iPad app, that notice tells you when a wall of yours is public",
            "also if you only use the iPhone and iPad app, visitors read none of your comments",
            "The text of comments you wrote before this rule came, or while the wall was not public, is never shown",
            "a visitor who is not a member sees on this website and in the iPhone and iPad app:",
            "In the app, the line under a boulder's name says \"a setter\"; its activity can still say that you set it, under the made-up name;",
            "On the website, a signed-in visitor is not shown a member who shares their info if one of them blocked the other. The app makes no such exception: there they are shown, as to anybody who is signed out.",
            "On a wall's simple page (its address has /public/ in it) and in versions of the iPhone and iPad app that do not show the text of comments yet, such a visitor reads none of your comments",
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
            "Once an admin has decided, the note and a typed name are deleted, and the admins no longer see your address there",
            "the report keeps a copy of the note, and an e-mail with the note goes to the operator",
            "Deleting your account cannot take back that e-mail",
            "a placeholder comes in one of three widths",
            "The wall's name, description and photos are public",
            "the boulders' names, their custom rules and the days they were created and published",
            "its admins see your name, your e-mail address if your account has one and whether it is confirmed, how many days old your account is",
            "On a gym's wall, the gym's admins are among them",
            "They see your name and address as they are in your account at that time",
            "or with an older version of the app, do not show your address",
            "your name stays in their list of blocked accounts until they unblock you, if the form told you the admins see it or your account shares its info",
            "stays on record until you delete your account",
            "If you ask to join a wall, its admins see it (see below).",
            "Last updated: 1 January 2027",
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

    /// <summary>Who does not share is not always there under a made-up name: "Nothing" is an answer, too.</summary>
    [Fact]
    public void EveryPromiseOfAMadeUpName_SaysThatSomeAreNotShownAtAll()
    {
        var card = Normalised(Read("Pages", "Walls", "PublicWallCard.razor"));
        foreach (var text in new[] { GuestNote.MadeUpNames, GuestNote.Scores, PublicWallPoints.MembersKnow, card })
        {
            Assert.Contains("made-up name", text, StringComparison.Ordinal);
            Assert.Contains("or not at all if they chose that", text, StringComparison.Ordinal);
        }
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
