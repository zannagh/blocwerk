// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Blocwerk.Core.Tests.WallProducts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SkiaSharp;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary><see cref="WallProductScene"/> with a folder for the shapes' files.</summary>
internal sealed class HoldModelScene : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("hold-models-").FullName;

    private HoldModelScene(WallProductScene wall, Dictionary<string, string?> settings)
    {
        Wall = wall;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:WallImage:StoragePath"] = folder })
            .Build();
        Files = new HoldModelFiles(new BlocwerkSettings(configuration));
    }

    public WallProductScene Wall { get; }

    public HoldModelFiles Files { get; }

    public Guid WallId => Wall.H.WallId;

    public Guid ProductId => Wall.ProductId;

    public static async Task<HoldModelScene> CreateAsync(params (string Name, long Value)[] limits) => new(
        await WallProductScene.CreateAsync(),
        limits.ToDictionary(l => $"Blocwerk:HoldModels:{l.Name}", l => (string?)l.Value.ToString()));

    public static byte[] Glb(SKColor? color = null) => TestGlb.Make(texture: TestGlb.Jpeg(8, color ?? SKColors.Red));

    public WallHoldProductService Service(bool kiosk = false)
    {
        var context = Substitute.For<IKioskContext>();
        context.IsKiosk.Returns(kiosk);
        context.KioskWallId.Returns(kiosk ? WallId : null);
        context.KioskApiKeyId.Returns(kiosk ? Guid.NewGuid() : null);
        var keys = Substitute.For<IKioskKeyValidator>();
        keys.IsKeyValidAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        return new WallHoldProductService(
            Wall.H.DbContextFactory, Wall.H.CurrentUser, context, NullLogger<WallHoldProductService>.Instance, keys,
            new PublicOnlyDbContextFactory(Wall.H.RootContextFactory, PublicWallsSwitch.On), Files);
    }

    public IReadOnlyList<string> StoredFiles() =>
        [.. Directory.GetFiles(Path.Combine(folder, "hold-models")).Select(Path.GetFileName).OfType<string>()];

    public async Task<IReadOnlyList<HoldModelView>> SeenOnAsync(Guid wallId) => (await Service().GetAsync(wallId, ProductId))!.Models;

    public void Dispose()
    {
        Wall.Dispose();
        Directory.Delete(folder, recursive: true);
    }
}
