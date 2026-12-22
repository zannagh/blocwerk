// <copyright file="ActionErrorTextTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Runtime.CompilerServices;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>A failed action on a page: a refusal is shown as written, anything else is logged and stays internal.</summary>
public class ActionErrorTextTests
{
    private static readonly Guid WallId = Guid.NewGuid();

    private readonly ILogger logger = Substitute.For<ILogger>();

    [Fact]
    public void ARefusalWrittenForThePerson_IsShown_AndNotLogged()
    {
        Assert.Equal("Publish failed: Select a hold", Describe(new UserFacingException("Select a hold")));
        Assert.Equal("Publish failed: Not from a kiosk", Describe(new KioskRestrictedException("Not from a kiosk")));
        Assert.Empty(logger.ReceivedCalls());
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TimeoutException))]
    public void AnUnexpectedError_IsLogged_AndItsTextStaysInternal(Type type)
    {
        var error = (Exception)Activator.CreateInstance(type, "relation \"Holds\" does not exist")!;

        Assert.Equal("Publish failed. Try again.", Describe(error));
        AssertLogged(error);
    }

    [Fact]
    public void AMissingRight_IsSaid_WithoutTheIdsOfTheGuard()
    {
        var error = new UnauthorizedAccessException($"User {Guid.NewGuid()} is not an admin of wall {WallId}.");

        var text = Describe(error);

        Assert.StartsWith("Publish failed: you are not allowed", text);
        Assert.DoesNotContain(WallId.ToString(), text);
        AssertLogged(error);
    }

    [Fact]
    public void TheWallPage_PutsNoRawErrorIntoAMessage()
    {
        var pages = Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Walls");
        var files = Directory.GetFiles(pages, "WallDetail*").Where(f => f.EndsWith(".razor") || f.EndsWith(".cs")).ToList();

        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.DoesNotContain("{ex.Message}", File.ReadAllText(f)));
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    private string Describe(Exception ex) => ActionErrorText.Describe(ex, logger, "Publish failed", WallId);

    private void AssertLogged(Exception error) =>
        Assert.Contains(logger.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ILogger.Log) && c.GetArguments().Contains(error));
}
