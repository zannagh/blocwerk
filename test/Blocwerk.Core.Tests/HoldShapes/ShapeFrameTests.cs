// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts.Grips;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>A frame that takes over none is the file's hash's, and an empty one counts as missing.</summary>
public sealed class ShapeFrameTests
{
    [Fact]
    public async Task UnlinkedAndLinkedAgain_TheSameFileHasTheSameFrame()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId);
        var first = (await s.RowAsync(s.WallId))!;

        await s.Service().RemoveModelAsync(s.WallId, s.ProductId, A);
        await LinkAsync(s, s.WallId);

        var again = (await s.RowAsync(s.WallId))!;
        Assert.Equal((first.FrameId, ShapeFrame.Of(first.Sha256)), (again.FrameId, again.FrameId));
    }

    [Fact]
    public async Task AnEmptyFrame_IsNeverPassedOn_AndTheSweepFillsIt()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId);
        var frame = (await s.RowAsync(s.WallId))!.FrameId;
        await EmptyAsync(s);

        await LinkAsync(s, s.Wall.OtherWallId);
        await LinkAsync(s, s.WallId);

        Assert.Equal(frame, (await s.RowAsync(s.Wall.OtherWallId))!.FrameId);
        Assert.Equal(frame, (await s.RowAsync(s.WallId))!.FrameId);
        await EmptyAsync(s);
        await HoldModelSweeps.RunAsync(s);
        Assert.Equal(frame, (await s.RowAsync(s.WallId))!.FrameId);
    }

    [PostgresFact]
    public async Task TheMigrationsFormula_IsTheSameOne()
    {
        using var database = PostgresTestDatabase.Create();
        var sha = System.Security.Cryptography.SHA256.HashData([1, 2, 3]);
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT encode(substring(@sha from 1 for 16), 'hex')::uuid", connection);
        command.Parameters.AddWithValue("sha", sha);

        Assert.Equal(ShapeFrame.Of(sha), (Guid)(await command.ExecuteScalarAsync())!);
    }

    private static Task LinkAsync(HoldModelScene s, Guid wallId) => s.Service().SetModelAsync(wallId, s.ProductId, A, HoldModelScene.Glb());

    private static async Task EmptyAsync(HoldModelScene s)
    {
        await using var db = s.Wall.H.CreateContext();
        await db.HoldProductModels.ExecuteUpdateAsync(x => x.SetProperty(m => m.FrameId, Guid.Empty));
    }
}
