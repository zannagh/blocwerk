// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The builder's page over time: a lost answer, another gym in the same page, and leaving while it starts.</summary>
public sealed class GymMapBuilderLifetimeTests
{
    private readonly IJSRuntime js = Substitute.For<IJSRuntime>();
    private readonly IJSObjectReference module = Substitute.For<IJSObjectReference>();
    private readonly IJSObjectReference script = Substitute.For<IJSObjectReference>();

    public GymMapBuilderLifetimeTests()
    {
        js.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]>()).Returns(new ValueTask<IJSObjectReference>(module));
        module.InvokeAsync<IJSObjectReference>("mount", Arg.Any<object?[]>()).Returns(new ValueTask<IJSObjectReference>(script));
    }

    [Fact]
    public async Task ASaveWhoseAnswerGotLost_IsNotTakenForSomebodyElses()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await OpenAsync(h, w.Owner, w.GymId, async page =>
        {
            var draft = await page.Calls.Latest();
            var first = Labelled(draft.Document, "Bar");
            await page.Calls.Save(first, draft.Revision);

            var next = await page.Calls.Save(Labelled(draft.Document, "Desk"), draft.Revision, [first]);

            Assert.True(next.Stored);
            Assert.Equal("Desk", Assert.Single((await page.Calls.Latest()).Document.Floors[0].Labels).Text);
        });
    }

    [Fact]
    public async Task AnotherGym_GetsAScriptOfItsOwn_AndItsSaves()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (other, _) = await GymKit.GymAsync(h, "Kraftraum", (w.Owner, GymRole.Admin));
        await OpenAsync(h, w.Owner, w.GymId, async page =>
        {
            await StartAsync(page);

            await page.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["GymId"] = other }));
            await StartAsync(page);

            Assert.Contains("dispose", Calls(script));
            Assert.Equal(2, Calls(module).Count(c => c == "mount"));
            var draft = await page.Calls.Latest();
            Assert.Contains(other.ToString(), draft.Pictures, StringComparison.Ordinal);
            await page.Calls.Save(Labelled(draft.Document, "Bar"), draft.Revision);
            Assert.Single((await GymMapKit.MapsAs(h, w.Owner).DraftAsync(other)).Document.Floors[0].Labels);
        });
    }

    [Fact]
    public async Task ASaveStillOnItsWay_IsStoredForItsOwnGym_AfterTheJump()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (other, _) = await GymKit.GymAsync(h, "Kraftraum", (w.Owner, GymRole.Admin));
        await OpenAsync(h, w.Owner, w.GymId, async page =>
        {
            await StartAsync(page);
            var first = page.Calls;
            var draft = await first.Latest();
            await page.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["GymId"] = other }));
            Assert.Equal(draft.Revision, (await page.Calls.Latest()).Revision);

            await first.Save(Labelled(draft.Document, "Bar"), draft.Revision);

            var maps = GymMapKit.MapsAs(h, w.Owner);
            Assert.Equal((0, 0), ((await maps.DraftAsync(other)).Revision, (await maps.DraftAsync(other)).Document.Floors[0].Labels.Count));
            Assert.Equal("Bar", Assert.Single((await maps.DraftAsync(w.GymId)).Document.Floors[0].Labels).Text);
        });
    }

    [Fact]
    public async Task OfTwoQuickJumps_TheLaterGymStays()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (first, _) = await GymKit.GymAsync(h, "Kraftraum", (w.Owner, GymRole.Admin));
        var (second, _) = await GymKit.GymAsync(h, "Turm", (w.Owner, GymRole.Admin));
        var closing = new TaskCompletionSource<IJSVoidResult>();
        script.InvokeAsync<IJSVoidResult>("dispose", Arg.Any<object?[]>()).Returns(new ValueTask<IJSVoidResult>(closing.Task));
        await OpenAsync(h, w.Owner, w.GymId, async page =>
        {
            await StartAsync(page);

            var jump = page.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["GymId"] = first }));
            await page.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?> { ["GymId"] = second }));
            closing.SetResult(null!);
            await jump;

            Assert.Contains(second.ToString(), (await page.Calls.Latest()).Pictures, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task LeftBeforeTheScriptCame_NothingIsMounted()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var import = new TaskCompletionSource<IJSObjectReference>();
        js.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]>()).Returns(new ValueTask<IJSObjectReference>(import.Task));
        await OpenAsync(h, w.Owner, w.GymId, async page =>
        {
            var starting = StartAsync(page);
            await page.DisposeAsync();

            import.SetResult(module);
            await starting;

            Assert.DoesNotContain("mount", Calls(module));
        });
    }

    private static Task StartAsync(IHandleAfterRender page) => page.OnAfterRenderAsync();

    private static IEnumerable<string> Calls(IJSObjectReference of) =>
        of.ReceivedCalls().Select(c => c.GetArguments().FirstOrDefault() as string).OfType<string>().ToList();

    private static GymMapDocument Labelled(GymMapDocument map, string text) =>
        new([map.Floors[0] with { Labels = [new GymMapLabel(Guid.NewGuid(), text, 2, 2)] }]);

    private async Task OpenAsync(WallTestHarness h, User who, Guid gymId, Func<GymMapBuilder, Task> then) =>
        await GymPageKit.RenderAsync<GymMapBuilder>(
            h, who, $"gyms/{gymId}/map", new() { ["GymId"] = gymId }, maps: GymMapKit.MapsAs(h, who), js: js,
            whileOpen: kit => then(kit.The<GymMapBuilder>()));
}
