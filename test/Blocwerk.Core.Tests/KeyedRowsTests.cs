// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Membership;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Pages.Walls.WallPage;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A list whose rows can hold an open question keys them: when a row above goes, the question stays with what it was
/// asked about, and confirming it acts on that and not on the next one.
/// </summary>
public sealed class KeyedRowsTests
{
    private static readonly Guid WallId = Guid.NewGuid();

    [Fact]
    public async Task AMemberWhoLeaves_DoesNotHandTheOpenRemoveQuestionToTheNext()
    {
        var membership = Substitute.For<IWallMembershipService>();
        await using var services = Services(s => s.AddSingleton(membership));
        var (owner, bea, cee, dee) = (Member("Ann"), Member("Bea"), Member("Cee"), Member("Dee"));
        var wall = new Wall { Id = WallId, Name = "Alpha", OwnerId = owner.UserId };
        ParameterView Parameters(params WallMember[] members) => ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(WallMembersPanel.WallId)] = WallId,
            [nameof(WallMembersPanel.Wall)] = wall,
            [nameof(WallMembersPanel.Members)] = members.ToList(),
            [nameof(WallMembersPanel.BlockedIds)] = new HashSet<Guid>(),
            [nameof(WallMembersPanel.CurrentUserId)] = owner.UserId,
            [nameof(WallMembersPanel.IsAdmin)] = true,
            [nameof(WallMembersPanel.IsGuest)] = false,
            [nameof(WallMembersPanel.Kiosk)] = new WallKioskConsent(),
        });
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<WallMembersPanel>(Parameters(owner, bea, cee, dee));
        await Click(renderer, "member-end-btn", 1);

        await renderer.GiveAsync(Parameters(owner, cee, dee));

        var question = Assert.Single((await renderer.ReadAsync()).Elements, e => e["class"] == "confirm-action-question");
        Assert.Contains("Remove Cee ", question.Text, StringComparison.Ordinal);
        await Click(renderer, "btn-danger", 0);
        await membership.Received(1).RemoveMemberAsync(WallId, cee.UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARemovedScan_DoesNotHandTheOpenQuestionToTheNext()
    {
        var scans = Substitute.For<IWallScanService>();
        var (first, second, third) = (Scan(), Scan(), Scan());
        scans.ListAsync(WallId, Arg.Any<CancellationToken>()).Returns([first, second, third], [second, third]);
        scans.MayDeleteAsync(Arg.Any<CancellationToken>()).Returns(true);
        await using var services = Services(s =>
        {
            s.AddSingleton(scans);
            s.AddSingleton(Substitute.For<IWallUpdateModeService>());
            s.AddSingleton(Substitute.For<IWallScanProcessService>());
        });
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<WallScanList>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(WallScanList.WallId)] = WallId }));
        await Click(renderer, "btn-secondary", 1);
        await Click(renderer, "btn-secondary", 0);
        await Click(renderer, "btn-danger", 0);

        await Click(renderer, "btn-danger", 0);

        await scans.Received(1).DeleteAsync(WallId, second.ScanId, Arg.Any<CancellationToken>());
        await scans.DidNotReceive().DeleteAsync(WallId, third.ScanId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ARemovedVolume_DoesNotHandTheOpenQuestionToTheNext()
    {
        var volumes = Substitute.For<IWallVolumeService>();
        var (one, two, three) = (Volume(1), Volume(2), Volume(3));
        volumes.ListAsync(WallId, Arg.Any<CancellationToken>()).Returns([one, two, three], [one with { IsRemoved = true }, two, three]);
        await using var services = Services(s => s.AddSingleton(volumes));
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<WallVolumeList>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(WallVolumeList.WallId)] = WallId }));
        await Click(renderer, "btn-danger-soft", 1);
        await Click(renderer, "btn-danger-soft", 0);
        await Click(renderer, "btn-danger", 0);

        await Click(renderer, "btn-danger", 0);

        await volumes.Received(1).SetRemovedAsync(WallId, two.Id, true, Arg.Any<CancellationToken>());
        await volumes.DidNotReceive().SetRemovedAsync(WallId, three.Id, true, Arg.Any<CancellationToken>());
    }

    // The nth button of a class, as the page stands now.
    private static async Task Click(LivePageRenderer renderer, string cssClass, int nth)
    {
        var buttons = (await renderer.ReadAsync()).Elements
            .Where(e => e.Tag == "button" && e["class"].Split(' ').Contains(cssClass)).ToList();
        Assert.True(buttons.Count > nth, $"no {cssClass} button number {nth}");
        await renderer.FireAsync(buttons[nth], "click", new MouseEventArgs());
    }

    private static ServiceProvider Services(Action<IServiceCollection> add)
    {
        var js = Substitute.For<IJSRuntime>();
        js.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]?>())
            .Returns(new ValueTask<IJSObjectReference>(Substitute.For<IJSObjectReference>()));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(js);
        services.AddSingleton(Substitute.For<IKioskContext>());
        services.AddSingleton<NavigationManager>(new Address());
        add(services);
        return services.BuildServiceProvider();
    }

    private static WallMember Member(string name)
    {
        var id = Guid.NewGuid();
        return new WallMember { UserId = id, WallId = WallId, Role = WallRole.Member, User = new User { Id = id, DisplayName = name, Identifier = name } };
    }

    private static WallScanSummary Scan() => new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, null, null, null, 0, Status: WallCaptureStatus.Received);

    private static WallVolumeSummary Volume(int index) => new(Guid.NewGuid(), index, "facet", 1, 100, 1, 0, false);

    private sealed class Address : NavigationManager
    {
        public Address() => Initialize("http://localhost/", "http://localhost/");
    }
}
