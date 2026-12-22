// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The account cards, blocking, reporting and the report queue: a sentence written for the person is shown as it is, the
/// text of any other error is not.
/// </summary>
public class AccountAndReportErrorTextTests
{
    private const string Ours = "Please wait 15 minutes.";

    private readonly ICurrentUserService users = Substitute.For<ICurrentUserService>();
    private readonly IUserBlockService blocks = Substitute.For<IUserBlockService>();
    private readonly IContentReportService reports = Substitute.For<IContentReportService>();

    /// <summary>The errors a report or a block can end with, and what the page says.</summary>
    public static TheoryData<Exception, string> ReportFailures => new()
    {
        { new UserFacingException(Ours), Ours },
        { new KioskRestrictedException(Ours), Ours },
        { new ContentReportLimitException(), ContentReportLimitException.Refusal },
        { new InvalidOperationException("User not found"), ReportErrorText.Gone },
        { new InvalidOperationException(ContentReportService.ReportNotFoundMessage), ReportErrorText.Gone },
        { new InvalidOperationException("relation \"UserBlocks\""), ReportErrorText.Failed },
        { new UnauthorizedAccessException("User 1234"), ActionErrorText.NotAllowed },
        { new TimeoutException("10.0.0.1:5432"), ReportErrorText.Failed },
        { new OperationCanceledException("a task"), ReportErrorText.Failed },
    };

    /// <summary>The errors an account card can end with, and whether they are written for the person.</summary>
    public static TheoryData<Exception, bool> AccountFailures => new()
    {
        { new UserFacingException(Ours), true },
        { new KioskRestrictedException(Ours), true },
        { new InvalidOperationException("relation \"Users\""), false },
        { new TimeoutException("10.0.0.1:5432"), false },
    };

    [Theory]
    [MemberData(nameof(ReportFailures))]
    public async Task Blocking_AndTheListOfBlockedPeople_SayWhatFailed(Exception error, string expected)
    {
        blocks.BlockAsync(default).ThrowsAsyncForAnyArgs(error);
        blocks.UnblockAsync(default).ThrowsAsyncForAnyArgs(error);
        blocks.ListAsync().ThrowsAsyncForAnyArgs(error);

        Assert.Equal(expected, await ErrorAsync(new ContentMenu { AuthorId = Guid.NewGuid() }, "ToggleBlockAsync"));
        Assert.Equal(expected, await ErrorAsync(new ContentMenu { AuthorId = Guid.NewGuid(), Blocked = true }, "ToggleBlockAsync"));
        Assert.Equal(expected, await ErrorAsync(new ReportDialog { AuthorId = Guid.NewGuid() }, "BlockAsync"));
        Assert.Equal(expected, await ErrorAsync(new ProfileBlockedPeople(), "OnInitializedAsync"));
        Assert.Equal(expected, await ErrorAsync(new ProfileBlockedPeople(), "UnblockAsync", new BlockedPerson(Guid.NewGuid(), "A", default)));
    }

    [Theory]
    [MemberData(nameof(ReportFailures))]
    public async Task TheReportQueue_SaysWhatFailed_AlsoAfterReadingTheListAgain(Exception error, string expected)
    {
        reports.ListAsync(default, default).ReturnsForAnyArgs(Array.Empty<ContentReportView>());

        Assert.Equal(expected, await ErrorAsync(new ReportQueue(), "HandleAsync", (Func<Task>)(() => Task.FromException(error))));
    }

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task TheTwoFactorCard_SaysWhatFailed(Exception error, bool written)
    {
        users.BeginTotpEnrollmentAsync(default).ThrowsAsyncForAnyArgs(error);
        users.ConfirmTotpAsync(default!).ThrowsAsyncForAnyArgs(error);
        users.DisableTotpAsync(default!).ThrowsAsyncForAnyArgs(error);

        async Task SaysAsync(string method, string otherwise) =>
            Assert.Equal(written ? Ours : otherwise, await ErrorAsync(new ProfileAccountPane(), method));

        await SaysAsync("EnableTotpAsync", "Couldn't start two-factor setup. Please try again.");
        await SaysAsync("ConfirmTotpAsync", "Couldn't verify that code. Please try again.");
        await SaysAsync("DisableTotpAsync", "Couldn't disable two-factor. Please try again.");
    }

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task TheProfilePhoto_SaysWhatFailed(Exception error, bool written)
    {
        users.SetAvatarAsync(default, default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal(written ? Ours : "Couldn't update your photo. Please try again.", await PhotoAsync(users, "image/png"));
        Assert.Equal(written ? Ours : "Couldn't remove your photo. Please try again.", await ErrorAsync(new ProfileIdentityCard(), "RemoveAvatarAsync"));
    }

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task TheDisplayName_SaysWhatFailed(Exception error, bool written)
    {
        users.SetDisplayNameAsync(default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal(written ? Ours : "Couldn't update your display name. Please try again.", await NameErrorAsync());
    }

    /// <summary>The page keeps an unexpected error's text to itself, so the log is the only place that has it.</summary>
    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task AnUnexpectedErrorOnTheAccountCards_IsLogged(Exception error, bool written)
    {
        users.SetAvatarAsync(default, default).ThrowsAsyncForAnyArgs(error);
        users.SetDisplayNameAsync(default).ThrowsAsyncForAnyArgs(error);
        var identity = Substitute.For<ILogger<ProfileIdentityCard>>();
        var email = Substitute.For<ILogger<ProfileEmailCard>>();
        var step = () => Task.FromException(error);

        await PageActions.ShownAfterAsync(new ProfileIdentityCard(), "RemoveAvatarAsync", [users, identity]);
        await PageActions.ShownAfterAsync(new ProfileIdentityCard(), "SaveDisplayNameAsync", [users, identity]);
        await PageActions.ShownAfterAsync(new ProfileEmailCard(), "RunAsync", [email], step);

        Assert.Equal(written ? 0 : 2, Logged(identity, error));
        Assert.Equal(written ? 0 : 1, Logged(email, error));
    }

    [Fact]
    public async Task ADisplayNameWithHiddenCharacters_KeepsItsOwnSentence()
    {
        users.SetDisplayNameAsync(default).ThrowsAsyncForAnyArgs(new ArgumentException("Parameter 'name'"));

        Assert.Equal(DisplayNameRules.InvisibleCharacterMessage, await NameErrorAsync());
    }

    [Theory]
    [MemberData(nameof(AccountFailures))]
    public async Task TheEmailCard_SaysWhatFailed(Exception error, bool written)
    {
        var step = () => Task.FromException(error);

        Assert.Equal(written ? Ours : "That didn't work. Please try again.", await ErrorAsync(new ProfileEmailCard(), "RunAsync", step));
    }

    [Fact]
    public async Task TheServicesOwnSentences_ReachTheCards()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var real = MeProfileControllerTests.RealCurrentUser(h, h.Owner);

        Assert.Equal("Avatar image must be a JPEG, PNG or WebP file.", await PhotoAsync(real, "image/gif"));
        Assert.Equal("That file is not the image type it says it is.", await PhotoAsync(real, "image/png"));
        Assert.Equal("Set a password before enabling two-factor authentication.", await ErrorAsync(new ProfileAccountPane(), "EnableTotpAsync", real));
    }

    private static int Logged(ILogger logger, Exception error) =>
        logger.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments().Contains(error));

    private async Task<string?> NameErrorAsync()
    {
        var card = new ProfileIdentityCard();
        await ErrorAsync(card, "SaveDisplayNameAsync");
        return (string?)typeof(ProfileIdentityCard).GetField("nameError", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(card);
    }

    private Task<string?> PhotoAsync(ICurrentUserService service, string type)
    {
        var file = Substitute.For<IBrowserFile>();
        file.ContentType.Returns(type);
        file.OpenReadStream(default, default).ReturnsForAnyArgs(_ => new MemoryStream([1, 2, 3, 4]));
        return ErrorAsync(new ProfileIdentityCard(), "OnAvatarSelectedAsync", service, new InputFileChangeEventArgs([file]));
    }

    private Task<string?> ErrorAsync(object card, string method, params object[] arguments) => ErrorAsync(card, method, users, arguments);

    private Task<string?> ErrorAsync(object card, string method, ICurrentUserService service, params object[] arguments) =>
        PageActions.ShownAfterAsync(card, method, [service, blocks, reports], arguments);
}
