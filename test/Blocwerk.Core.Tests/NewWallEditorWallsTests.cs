// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>Which walls get the new editor: none unless named, and a typo is never read as "none".</summary>
public class NewWallEditorWallsTests
{
    private static readonly Guid Attic = Guid.Parse("7b0f0c39-3b35-4f0c-8a55-0d6f2b1c9e11");
    private static readonly Guid Other = Guid.Parse("c0b8f0de-5a0e-4a57-9d0c-3f0f3a6a7e22");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void NothingNamed_EveryWallKeepsTodaysEditor(string? value)
    {
        var walls = Read(value);

        Assert.False(walls.Has(Attic));
        Assert.False(walls.Has(null));
    }

    [Fact]
    public void ANamedWall_HasIt_AndNoOther()
    {
        var walls = Read($" {Attic.ToString().ToUpperInvariant()} ,");

        Assert.True(walls.Has(Attic));
        Assert.False(walls.Has(Other));
        Assert.False(walls.Has(null));
    }

    [Theory]
    [InlineData("all")]
    [InlineData("All")]
    public void All_IsEveryWall_AndTheEditorsWithoutOne(string value)
    {
        var walls = Read(value);

        Assert.True(walls.Has(Attic));
        Assert.True(walls.Has(null));
    }

    [Fact]
    public void ATypo_StopsTheStart()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Read($"{Attic},alle"));

        Assert.Contains("'alle'", error.Message);
    }

    [Fact]
    public void TheSettings_ReadIt()
    {
        var settings = new BlocwerkSettings(Configuration(Attic.ToString()));

        Assert.True(settings.NewEditorWalls.Has(Attic));
        Assert.False(new BlocwerkSettings().NewEditorWalls.Has(Attic));
    }

    private static NewWallEditorWalls Read(string? value) =>
        NewWallEditorWalls.Read(Configuration(value).GetSection("Blocwerk"));

    private static IConfiguration Configuration(string? value) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = value })
        .Build();
}
