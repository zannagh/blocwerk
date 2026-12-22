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
    [InlineData("Only you see these climbs one by one. They count in your progression, which everybody who shares a wall with you can open. Whoever helps run a gym counts as sharing each of its walls.")]
    [InlineData("If the gym is deleted, your climbs stay, without the gym")]
    [InlineData("The others who run the gym and the administrators of this server see it with your name; the gym's page names nobody")]
    [InlineData("That record holds no names of people, and it stays when you delete your account")]
    [InlineData("If the maintainer deletes their account, the gym passes to its longest-standing other admin. If there is none, the gym is hidden")]
    [InlineData("A gym's wall is public because it is in the gym, not by a switch of its owner")]
    [InlineData("switched it on for visitors, never on a gym's wall")]
    [InlineData("<strong>When you last signed out everywhere or set a new password</strong>")]
    [InlineData("the climbs you logged by grade, your training activities")]
    [InlineData("<li>Your roles in gyms, and the gyms you suggested, with your reasons</li>")]
    public void ThePrivacyPage_Says(string claim) =>
        Assert.Contains(claim, Page("Privacy.razor"), StringComparison.Ordinal);

    [Theory]
    [InlineData("GitHub / Google / Microsoft / Apple logins")]
    [InlineData("and the climbs you logged by grade (@preview.TrainingSessionsRemoved in total)")]
    [InlineData("A gym you maintain passes to its longest-standing other admin; without one it is hidden")]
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
