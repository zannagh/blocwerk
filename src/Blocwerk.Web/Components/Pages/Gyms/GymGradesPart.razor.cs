// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// A gym's table of levels. A change counts at once; one that changes boulders' grades is asked about first, with how many
/// change. A refused one changes nothing.
/// </summary>
public partial class GymGradesPart
{
    private Guid shown;
    private bool font = true;
    private bool busy;
    private bool switching;
    private int tries;
    private IReadOnlyList<GradeLevelRow>? proposed;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets the table as it was read.</summary>
    internal GymGradeTable? Table { get; private set; }

    /// <summary>Gets the offered levels as they are shown: the stored ones, or the proposed ones while asking.</summary>
    internal IReadOnlyList<GradeLevelRow> Rows { get; private set; } = [];

    /// <summary>Gets what the proposed change would do to boulders, while asking.</summary>
    internal IReadOnlyList<GradeLevelChange> Asked { get; private set; } = [];

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    private IReadOnlyList<string> Retired => Table?.Levels.Where(l => l.IsRetired).Select(l => l.Name).ToList() ?? [];

    [Inject]
    private IGymGradeLevelService Levels { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private ILogger<GymGradesPart> Logger { get; set; } = null!;

    /// <summary>Starts a gym that has no levels with the usual eight.</summary>
    internal Task UseEightAsync() => ProposeAsync(GradeLevelRules.Eight);

    /// <summary>Adds a level on top.</summary>
    internal Task AddAsync() => ProposeAsync(GradeLevelDraft.Add(Rows));

    /// <summary>Changes one row.</summary>
    internal Task ChangeAsync(int at, GradeLevelRow changed) => ProposeAsync(GradeLevelDraft.Change(Rows, at, changed));

    /// <summary>Leaves one level out: retired when boulders have it.</summary>
    internal Task RemoveAsync(int at) => ProposeAsync(GradeLevelDraft.Remove(Rows, at));

    /// <summary>Saves the change that was asked about.</summary>
    internal Task ConfirmAsync() => RunAsync(async () =>
    {
        if (proposed is { } rows)
        {
            await SaveAsync(rows);
        }
    });

    /// <summary>Drops the change that was asked about.</summary>
    internal void Cancel()
    {
        (proposed, Asked, Error) = (null, [], null);
        Rows = GradeLevelDraft.Rows(Table!);
        tries++;
    }

    /// <summary>Opens the questions asked before the levels are switched on.</summary>
    internal void AskToSwitchOn() => switching = true;

    /// <summary>Switches the levels off.</summary>
    internal Task SwitchOffAsync() => RunAsync(async () =>
    {
        await Levels.SwitchOffAsync(GymId);
        await LoadAsync();
    });

    /// <summary>Reads the table again after the switch-on panel closes.</summary>
    internal async Task SwitchedAsync()
    {
        switching = false;
        await RunAsync(LoadAsync);
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (shown == GymId)
        {
            return;
        }

        (shown, Table, Error, switching) = (GymId, null, null, false);
        await RunAsync(async () =>
        {
            font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
            await LoadAsync();
        });
    }

    private bool Has(GradeLevelRow row) => row.Id is { } id && Table?.Used.Contains(id) == true;

    private async Task LoadAsync()
    {
        Table = await Levels.GetAsync(GymId);
        (Rows, proposed, Asked) = (GradeLevelDraft.Rows(Table), null, []);
    }

    private Task ProposeAsync(IReadOnlyList<GradeLevelRow> rows) => RunAsync(async () =>
    {
        (proposed, Asked) = (null, []);
        var changes = rows.Count > 0 ? await Levels.PreviewAsync(GymId, rows) : [];
        if (changes.Count == 0)
        {
            await SaveAsync(rows);
            return;
        }

        (proposed, Asked, Rows) = (rows, changes, rows);
    });

    private async Task SaveAsync(IReadOnlyList<GradeLevelRow> rows)
    {
        await Levels.SaveAsync(GymId, rows, Table!.Stamp);
        await LoadAsync();
    }

    // One change at a time. A refused one leaves the table as it is stored now.
    private async Task RunAsync(Func<Task> change)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await change();
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "Nothing was changed", wallId: null);
            await ReloadQuietlyAsync();
        }
        finally
        {
            tries++;
            busy = false;
        }
    }

    private async Task ReloadQuietlyAsync()
    {
        try
        {
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the levels of gym {GymId} again", GymId);
        }
    }
}
