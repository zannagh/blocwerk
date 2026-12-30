// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The privacy page and the page before deleting an account say what is kept of a person in gyms. What happens is held by
/// the tests of the erasure and of the gym roles; these hold that people are told.
/// </summary>
public class GymPrivacyTextTests
{
    [Theory]
    [InlineData("Only you see these climbs one by one. They count in your progression, which everybody who shares a wall with you can open. If you are a member of a gym's wall, the people who run the gym can open it too.")]
    [InlineData("If the gym is deleted, your climbs stay, without the gym")]
    [InlineData("The others who run the gym and the administrators of this server see it with your name; the gym's page names nobody")]
    [InlineData("In a gym's sections it is the gym's admins and moderators who see the report instead of a wall's admins")]
    [InlineData("your note as you wrote it, but neither who reported nor whose comment, video or boulder it is; the operator sees both")]
    [InlineData("taking down what they added and bringing back together what one person marked as gone")]
    [InlineData("It also says who marked a boulder as gone, which a gym can let every climber do")]
    [InlineData("sees how many boulders that are, but not who it was")]
    [InlineData("We store who is barred, by whom, since when and whether it was for a comment, a video or a boulder")]
    [InlineData("The bar ends when an admin lifts it or the person gets a role in the gym")]
    [InlineData("the blocks you made, and the blocks and bars against you</li>")]
    [InlineData("The record holds account numbers, not names of people. It stays when you delete your account; your number then leads to an account without a name.")]
    [InlineData("the administrators of this server read the record with the names, but not who marked a single boulder as gone")]
    [InlineData("If the maintainer deletes their account, the gym passes to its longest-standing other admin. If there is none, the gym is hidden")]
    [InlineData("A gym's wall is public because it is in the gym, not by a switch of its owner")]
    [InlineData("switched it on for visitors, never on a gym's wall")]
    [InlineData("<strong>When you last signed out everywhere or set a new password</strong>")]
    [InlineData("the climbs you logged by grade, your training activities")]
    [InlineData("<li>Your roles in gyms, your name on the versions of a gym's map, and the gyms you suggested, with your reasons</li>")]
    [InlineData("<strong>When you agreed to the community rules</strong>")]
    [InlineData("all members can get one when you join the wall or start a session on it yourself, and the setters of a boulder when you comment on it, send it or add a video to it")]
    [InlineData("It stops being public when it is taken out of the gym, or when the gym is hidden or deleted")]
    [InlineData("until it is used, taken back or has run out")]
    [InlineData("A suggestion you take back is deleted within about an hour, but not before it is a day old: until then it counts towards how many you can make in a day.")]
    [InlineData("The admins of the walls it works for see it with your name. If it is shared, admins of other walls see it too.")]
    [InlineData("A short fingerprint of each downloaded photo stays")]
    [InlineData("Of a photo that was never downloaded nothing stays, except in backups until they expire.")]
    [InlineData("stay with your account, whether it was downloaded or not, until you delete your account.")]
    [InlineData("The days the account was made and deleted stay on it")]
    [InlineData("If you connect a runner, we store the name you give it")]
    [InlineData("the runners you connected, and photos you gave to Wall Training</li>")]
    [InlineData("undoing a reset, publishing the gym's map, letting climbers add boulders,")]
    [InlineData("A picture of a floor plan that is put under the drawing is stored until it is taken away. Only the people who run the gym see it. We do not store who put it there.")]
    [InlineData("votes on the styles and hold types of a gym's boulder, favourites and the boulders you mark as projects")]
    [InlineData("place on the gym's map, and the styles and hold types the gym gives it. Comments, videos, names and climbers' votes on styles and hold types there are for people who are signed in.")]
    [InlineData("votes on a boulder's styles and hold types are shown as numbers too, without names, whatever you answered above. Yours counts only while you have a log of the boulder or if you added it, and you can take it back.")]
    [InlineData("For what you log, add and vote on there, it is performing the service you asked for (Art. 6(1)(b)).")]
    [InlineData("your grade votes, your votes on styles and hold types and your projects</li>")]
    public void ThePrivacyPage_Says(string claim) =>
        Assert.Contains(claim, Page("Privacy.razor"), StringComparison.Ordinal);

    [Theory]
    [InlineData("GitHub / Google / Microsoft / Apple logins")]
    [InlineData("and the climbs you logged by grade (@preview.TrainingSessionsRemoved in total)")]
    [InlineData("A gym you maintain passes to its longest-standing other admin; without one it is hidden")]
    [InlineData("Your favourites, projects, grade votes and votes on styles and hold types, your TopLogger connection")]
    public void TheDeletePage_Says(string claim) =>
        Assert.Contains(claim, Page("Settings", "DeleteAccount.razor"), StringComparison.Ordinal);

    private static string Page(params string[] parts) => Regex.Replace(
        File.ReadAllText(Path.Combine([RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", .. parts])), @"\s+", " ");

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
