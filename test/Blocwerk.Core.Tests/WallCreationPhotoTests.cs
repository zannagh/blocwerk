// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

public sealed class WallCreationPhotoTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Theory]
    [InlineData("text")]
    [InlineData("truncated")]
    [InlineData("oversize")]
    public async Task RefusalSurvivesSubmit(string kind)
    {
        using var h = new WallTestHarness();
        var page = await PageAsync(h);
        var bytes = kind switch
        {
            "text" => "text"u8.ToArray(),
            "truncated" => PanelCropFixture.Jpeg(128, 128)[..300],
            _ => new byte[12 * 1024 * 1024],
        };
        await SelectAsync(page, bytes);
        await InvokeAsync(page, "Submit");
        Assert.NotNull(Error(page));
        await using var db = h.CreateContext();
        Assert.Single(await db.Walls.ToListAsync());
    }

    [Fact]
    public async Task MissingTypeUsesPhotoBytes()
    {
        using var h = new WallTestHarness();
        var page = await PageAsync(h);
        await SelectAsync(page, PanelCropFixture.Jpeg(128, 128), type: string.Empty);
        await InvokeAsync(page, "Submit");
        await using var db = h.CreateContext();
        Assert.Equal("image/jpeg", (await db.Walls.SingleAsync(w => w.Id != h.WallId)).PhotoContentType);
    }

    [Fact]
    public async Task ReadFailureBlocksCreation()
    {
        using var h = new WallTestHarness();
        var page = await PageAsync(h);
        var stream = new MemoryStream();
        stream.Dispose();
        await SelectAsync(page, [1], stream);
        Assert.NotNull(Error(page));
        await InvokeAsync(page, "Submit");
        await using var db = h.CreateContext();
        Assert.Single(await db.Walls.ToListAsync());
    }

    [Fact]
    public async Task InvalidReselectionBlocksCreation()
    {
        using var h = new WallTestHarness();
        var page = await PageAsync(h);
        await SelectAsync(page, PanelCropFixture.Jpeg(128, 128));
        await SelectAsync(page, "text"u8.ToArray());
        Assert.NotNull(Error(page));
        await InvokeAsync(page, "Submit");
        await using var db = h.CreateContext();
        Assert.Single(await db.Walls.ToListAsync());
    }

    [Fact]
    public async Task PendingReadBlocksCreation()
    {
        using var h = new WallTestHarness();
        var page = await PageAsync(h);
        var stream = Substitute.For<Stream>();
        var pending = new TaskCompletionSource();
        stream.CopyToAsync(Arg.Any<Stream>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(pending.Task);
        var read = SelectAsync(page, [1], stream);
        await InvokeAsync(page, "Submit");
        pending.SetResult();
        await read;
        await using var db = h.CreateContext();
        Assert.Single(await db.Walls.ToListAsync());
    }

    private static async Task<WallCreate> PageAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(0);
        WallUpdateSessionFixture.NoDetections(h);
        var page = new WallCreate();
        typeof(WallCreate).GetProperty("WallService", Private)!.SetValue(page, h.WallService);
        typeof(WallCreate).GetProperty("Logger", Private)!.SetValue(page, NullLogger<WallCreate>.Instance);
        typeof(WallCreate).GetProperty("Navigation", Private)!.SetValue(page, new TestNavigation());
        typeof(WallCreate).GetProperty("Converter", Private)?.SetValue(page, new HeifCapturePhotoConverter(new WallCapturePipelineOptions()));
        typeof(WallCreate).GetField("_autoDetect", Private)!.SetValue(page, false);
        var model = typeof(WallCreate).GetField("_model", Private)!.GetValue(page)!;
        model.GetType().GetProperty("Name")!.SetValue(model, "New wall");
        return page;
    }

    private static Task SelectAsync(WallCreate page, byte[] bytes, Stream? stream = null, string type = "image/jpeg")
    {
        var file = Substitute.For<IBrowserFile>();
        file.Size.Returns(bytes.Length);
        file.ContentType.Returns(type);
        file.OpenReadStream(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(stream ?? new MemoryStream(bytes));
        return InvokeAsync(page, "OnFileSelected", new InputFileChangeEventArgs([file]));
    }

    private static Task InvokeAsync(WallCreate page, string method, params object[] args) =>
        (Task)typeof(WallCreate).GetMethod(method, Private)!.Invoke(page, args)!;

    private static string? Error(WallCreate page) => (string?)typeof(WallCreate).GetField("_error", Private)!.GetValue(page);

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("https://localhost/", "https://localhost/walls/create");

        protected override void NavigateToCore(string uri, bool forceLoad)
        {
        }
    }
}
