// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Web.State;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// An edit that begins after its browser has gone holds no deploy. The server works off a tap that was still on its way
/// when the connection dropped, and keeps the circuit for a reconnect: a lease taken then stood for about 13 minutes with
/// nobody at the page.
/// </summary>
public class EditLeaseAfterLeavingTests
{
    private static readonly Guid Wall = Guid.NewGuid();

    [Fact]
    public async Task AnEditBegunAfterTheConnectionWasLost_HoldsNothing_UntilTheBrowserIsBack()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        await using var circuit = new EditActivityCircuitHandler(activity, NullLogger<EditActivityCircuitHandler>.Instance);
        await circuit.OnConnectionUpAsync(null!, CancellationToken.None);
        await circuit.OnConnectionDownAsync(null!, CancellationToken.None);

        using var lease = activity.BeginWallEdit(Wall, userId: null);
        Assert.False(registry.IsBusy());

        // The phone was only out of reach: the editor is open on it, so from here on it is protected.
        await circuit.OnConnectionUpAsync(null!, CancellationToken.None);
        Assert.Equal(EditKind.WallEdit, Assert.Single(registry.Snapshot()).EditKind);

        lease.Dispose();
        Assert.False(registry.IsBusy());
    }

    [Fact]
    public async Task AnEditBegunAfterTheConnectionWasLost_AndEnded_DoesNotComeBack()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        await using var circuit = new EditActivityCircuitHandler(activity, NullLogger<EditActivityCircuitHandler>.Instance);
        await circuit.OnConnectionDownAsync(null!, CancellationToken.None);

        activity.BeginWallEdit(Wall, userId: null).Dispose();
        await circuit.OnConnectionUpAsync(null!, CancellationToken.None);

        Assert.False(registry.IsBusy());
    }

    /// <summary>A phone locked between two attempts: its editor was open before, and stays protected as before.</summary>
    [Fact]
    public async Task AnEditBegunBeforeTheConnectionWasLost_IsStillHeld()
    {
        var registry = new EditActivityRegistry();
        using var activity = new CircuitEditActivity(registry);
        await using var circuit = new EditActivityCircuitHandler(activity, NullLogger<EditActivityCircuitHandler>.Instance);
        await circuit.OnConnectionUpAsync(null!, CancellationToken.None);
        using var lease = activity.BeginWallEdit(Wall, userId: null);

        await circuit.OnConnectionDownAsync(null!, CancellationToken.None);

        Assert.True(registry.IsBusy());
        Assert.False(registry.IsBusy(DateTimeOffset.UtcNow + EditActivityPolicy.LeaseTimeToLive));
    }

    /// <summary>
    /// The new-boulder page first asks who is signed in and only then takes its lease. Left in between, in a tab that
    /// stays open, it took one nobody ever gave back.
    /// </summary>
    [Fact]
    public void TheNewBoulderPage_AsksWhetherItIsStillThere_BeforeItTakesItsLease()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "src/Blocwerk.Web/Components/Pages/Walls/BoulderCreate.razor"));
        var begin = page.IndexOf("_editLease = EditActivity.BeginBoulderCreate(", StringComparison.Ordinal);
        var asked = page.IndexOf("if (_disposed)", StringComparison.Ordinal);
        Assert.True(asked > 0 && asked < begin);
        Assert.DoesNotContain("await ", page[asked..begin]);

        var dispose = page.IndexOf("public void Dispose()", StringComparison.Ordinal);
        var flag = page.IndexOf("_disposed = true;", dispose, StringComparison.Ordinal);
        Assert.True(flag > dispose && flag < page.IndexOf("_editLease?.Dispose();", dispose, StringComparison.Ordinal));
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        return dir!.FullName;
    }
}
