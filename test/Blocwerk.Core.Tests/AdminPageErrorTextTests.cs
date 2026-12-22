// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Pages.Administration;
using Blocwerk.Web.Components.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>The app admins' pages: a sentence written for the admin is shown as it is, the text of any other error is not.</summary>
public class AdminPageErrorTextTests
{
    private const string Ours = "This wall has a demo already: refresh it instead.";

    private readonly IDemoAdminService demos = Substitute.For<IDemoAdminService>();
    private readonly IHoldProductAdminService products = Substitute.For<IHoldProductAdminService>();

    /// <summary>What an action can end with, and the text shown; null for the page's own sentence.</summary>
    public static TheoryData<Exception, string?> Failures => new()
    {
        { new UserFacingException(Ours), Ours },
        { new UnauthorizedAccessException("User 1234"), ActionErrorText.NotAllowed },
        { new InvalidOperationException("relation \"Walls\""), null },
        { new ArgumentException("Parameter 'connectionString'"), null },
        { new TimeoutException("10.0.0.1:5432"), null },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TheDemoCard_AndTheLookOver_SayWhatFailed(Exception error, string? shown)
    {
        demos.CreateAsync(default, default).ThrowsAsyncForAnyArgs(error);
        demos.LookOverAsync(default, default).ThrowsAsyncForAnyArgs(error);
        demos.SaveLookOverAsync(default, default!, default).ThrowsAsyncForAnyArgs(error);

        async Task SaysAsync(object page, string method, string otherwise) =>
            Assert.Equal(shown ?? otherwise, await PageActions.ShownAfterAsync(page, method, [demos]));

        await SaysAsync(new DemoAdminCard(), "CreateAsync", "That did not work. Reload the page and try again.");
        await SaysAsync(new DemoLookOverPage(), "LoadAsync", "The list could not be loaded. Reload the page and try again.");
        await SaysAsync(new DemoLookOverPage(), "SaveAsync", "Your changes could not be saved. Try again.");
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TheHoldProducts_SayWhatFailed(Exception error, string? shown)
    {
        Func<Task<string>> change = () => Task.FromException<string>(error);

        Assert.Equal(
            shown ?? "That did not work. Reload the page and try again.",
            await PageActions.ShownAfterAsync(new HoldProductsAdmin(), "RunAsync", [products, Substitute.For<IHoldProductService>()], change));
    }
}
