// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Where the words stand in the visitors' drawing of a section's piece of the map.</summary>
public sealed class PublicGymMapWordsTests
{
    // From 8.4,8.4 to 21.6,21.6.
    private static readonly MapCrop Crop = MapCrop.Around([new(10, 10), new(20, 10), new(20, 20), new(10, 20)]);

    [Fact]
    public void ANeighboursName_IsWrittenInThePartThatShows()
    {
        IReadOnlyList<GymMapPoint> neighbour = [new(0, 10), new(14, 10), new(14, 20), new(0, 20)];

        var name = PublicSectionName.Fit("Cave", Crop.Cut(neighbour), 1);

        Assert.NotNull(name);
        Assert.Equal((11.2, 15), (Math.Round(name.X, 6), Math.Round(name.Y, 6)));
        Assert.True(name.X - PublicSectionName.HalfWidth(name.Lines, 1) >= 8.4);
    }

    [Fact]
    public void ANeighbourWithTooLittleToShow_HasNoName()
    {
        Assert.Null(PublicSectionName.Fit("Cave", Crop.Cut([new(0, 10), new(9, 10), new(9, 20), new(0, 20)]), 1));
        Assert.Null(PublicSectionName.Fit("Cave", Crop.Cut([new(0, 0), new(5, 0), new(5, 5), new(0, 5)]), 1));
    }

    [Fact]
    public void AShapeWithoutItsMiddle_HasItsNameBesideIt()
    {
        var name = PublicSectionName.Fit("Cave", [new(0, 0), new(10, 0), new(10, 10), new(7, 10), new(7, 3), new(0, 3)], 1);

        Assert.NotNull(name);
        Assert.True(name.Y < 3 || name.X > 7, $"{name.X},{name.Y}");
    }

    [Theory]
    [InlineData(15, 15, true)]
    [InlineData(9, 15, false)]
    [InlineData(15, 21.5, false)]
    [InlineData(40, 15, false)]
    public void ALabel_IsLeftOutWhereItWouldBeCut(double x, double y, bool held) =>
        Assert.Equal(held, Crop.Holds(new GymMapLabel(Guid.NewGuid(), "Desk", x, y), 1));
}
