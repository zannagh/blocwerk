// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.Tests;

public class OutlineChunkerTests
{
    private const int Size = 1000;

    [Fact]
    public void Split_CoversEveryIndexOnce_AndIsDeterministic()
    {
        var random = new Random(5);
        var seeds = Enumerable.Range(0, 200)
            .Select(_ => new HoldSeed(random.NextDouble(), random.NextDouble(), 0.01, 0.02, 0.02))
            .ToList();

        var first = OutlineChunker.Split(seeds, Size, Size, 3);
        var again = OutlineChunker.Split(seeds, Size, Size, 3);

        Assert.Equal(Enumerable.Range(0, 200), first.SelectMany(c => c).Order());
        Assert.All(first, c => Assert.Equal(c.Order(), c));
        Assert.Equal(first.Select(c => c.ToList()), again.Select(c => c.ToList()));
    }

    [Fact]
    public void Split_SeparateHolds_AreBalanced()
    {
        var seeds = Grid(12, 10);

        var chunks = OutlineChunker.Split(seeds, Size, Size, 3);

        Assert.Equal(3, chunks.Count);
        Assert.All(chunks, c => Assert.InRange(c.Length, 39, 41));
    }

    [Fact]
    public void Split_AStripFollowsTheLongerAxis()
    {
        var seeds = Grid(12, 10);

        var wide = OutlineChunker.Split(seeds, 2000, 1000, 2);
        var tall = OutlineChunker.Split(seeds, 1000, 2000, 2);

        Assert.True(wide[0].Max(i => seeds[i].X) <= wide[1].Min(i => seeds[i].X));
        Assert.True(tall[0].Max(i => seeds[i].Y) <= tall[1].Min(i => seeds[i].Y));
    }

    [Fact]
    public void Split_ABaseAndTheHoldsOnIt_StayInOneChunk()
    {
        List<HoldSeed> seeds = [.. Enumerable.Range(0, 100).Select(i => new HoldSeed(0.005 + (0.01 * i), 0.5, 0.002, 0.004, 0.004))];
        seeds.Add(new HoldSeed(0.5, 0.5, 0.15, 0.3, 0.1));

        var chunks = OutlineChunker.Split(seeds, Size, Size, 2);

        var under = Enumerable.Range(0, 100).Where(i => Math.Abs(seeds[i].X - 0.5) <= 0.15).Append(100).ToList();
        Assert.Single(chunks, c => under.All(c.Contains));
    }

    [Fact]
    public void Split_ABasesNeighbourWithinTwiceItsRadius_StaysInTheBasesChunk()
    {
        List<HoldSeed> seeds = [.. Enumerable.Range(0, 100).Select(i => new HoldSeed(0.005 + (0.01 * i), 0.8, 0.002, 0.004, 0.004))];
        seeds.Add(new HoldSeed(0.5, 0.2, 0.05, 0.1, 0.1));
        seeds.Add(new HoldSeed(0.6, 0.2, 0.002, 0.004, 0.004));

        var chunks = OutlineChunker.Split(seeds, Size, Size, 2);

        Assert.Single(chunks, c => c.Contains(100) && c.Contains(101));
    }

    [Fact]
    public void Split_SeedsWithoutABox_UseTheirRadius()
    {
        HoldSeed[] near = [new(0.10, 0.5, 0.05), new(0.20, 0.5, 0.05), new(0.80, 0.5, 0.05)];

        var chunks = OutlineChunker.Split(near, Size, Size, 2);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(new[] { 0, 1 }, chunks[0]);
        Assert.Equal(new[] { 2 }, chunks[1]);
    }

    [Fact]
    public void Split_OneChunkOrOneSeed_IsTheWholeBatch()
    {
        var seeds = Grid(3, 3);

        Assert.Equal(Enumerable.Range(0, 9).ToArray(), Assert.Single(OutlineChunker.Split(seeds, Size, Size, 1)));
        Assert.Equal(new[] { 0 }, Assert.Single(OutlineChunker.Split([seeds[0]], Size, Size, 4)));
    }

    /// <summary>Holds on a grid, 0.07 apart, each 0.02 wide: none touches another.</summary>
    private static List<HoldSeed> Grid(int columns, int rows) =>
        [.. Enumerable.Range(0, columns * rows).Select(i => new HoldSeed(0.05 + (0.07 * (i % columns)), 0.05 + (0.07 * (i / columns)), 0.01, 0.02, 0.02))];
}
