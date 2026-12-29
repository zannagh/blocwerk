// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// A gym's table of levels. A change counts at once; one that changes boulders' grades is asked about first, with how many
/// change. A refused one changes nothing. While the levels are being switched on, the table is only read.
/// </summary>
public partial class GymGradesPart
{
    /// <summary>Shown when the table could not be read after a change, which may well be stored.</summary>
    internal const string UnreadMessage = "The levels could not be read again, so what you see may be out of date.";

    // How often a row was drawn anew, so a picker does not stay on what was refused.
    private readonly Dictionary<int, int> drawn = [];
    private Guid shown;
    private bool font = true;
    private bool busy;
    private bool switching;
    private IReadOnlyList<GradeLevelRow>? proposed;
    private int? askedRow;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets the table as it was read; null when it could not be.</summary>
    internal GymGradeTable? Table { get; private set; }

    /// <summary>Gets the offered levels as they are shown: the stored ones, or the proposed ones while asking.</summary>
    internal IReadOnlyList<GradeLevelRow> Rows { get; private set; } = [];

    /// <summary>Gets what the proposed change would do to boulders, while asking.</summary>
    internal IReadOnlyList<GradeLevelChange> Asked { get; private set; } = [];

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets the row whose change went wrong; null for anything else.</summary>
    internal int? ErrorRow { get; private set; }

    private IReadOnlyList<string> Retired => Table?.Levels.Where(l => l.IsRetired).Select(l => l.Name).ToList() ?? [];

    [Inject]
    private IGymGradeLevelService Levels { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private ILogger<GymGradesPart> Logger { get; set; } = null!;

    /// <summary>Starts a gym that has no levels with the usual eight.</summary>
    internal Task UseEightAsync() => ProposeAsync(GradeLevelRules.Eight, null);

    /// <summary>Adds a level on top.</summary>
    internal Task AddAsync() => ProposeAsync(GradeLevelDraft.Add(Rows), null);

    /// <summary>Changes one row.</summary>
    internal Task ChangeAsync(int at, GradeLevelRow changed)
    {
        var rows = GradeLevelDraft.Change(Rows, at, changed);

        // Clamped, or not taken at all: the pickers show what was picked, so the row is drawn anew.
        if (rows[at] != changed || busy || switching)
        {
            Redraw(at);
        }

        return ProposeAsync(rows, at);
    }

    /// <summary>Leaves one level out: retired when boulders have it.</summary>
    internal Task RemoveAsync(int at) => ProposeAsync(GradeLevelDraft.Remove(Rows, at), at);

    /// <summary>Saves the change that was asked about.</summary>
    internal Task ConfirmAsync() => RunAsync(
        async () =>
        {
            if (proposed is { } rows)
            {
                await SaveAsync(rows);
            }
        },
        askedRow);

    /// <summary>Drops the change that was asked about.</summary>
    internal void Cancel()
    {
        (proposed, Asked, Error, ErrorRow) = (null, [], null, null);
        Rows = Table is null ? [] : GradeLevelDraft.Rows(Table);
    }

    /// <summary>Opens the questions asked before the levels are switched on.</summary>
    internal void AskToSwitchOn()
    {
        Cancel();
        switching = true;
    }

    /// <summary>Switches the levels off.</summary>
    internal Task SwitchOffAsync() => RunAsync(
        async () =>
        {
            await Levels.SwitchOffAsync(GymId);
            await ReadAgainAsync();
        },
        null);

    /// <summary>Reads the table again after the switch-on panel closes.</summary>
    internal async Task SwitchedAsync()
    {
        switching = false;
        await ReadTableAsync();
    }

    /// <summary>Reads the table as it is stored now.</summary>
    internal async Task ReadTableAsync()
    {
        (Error, ErrorRow) = (null, null);
        await ReadAgainAsync();
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        if (shown == GymId)
        {
            return;
        }

        (shown, Table, Error, ErrorRow, switching) = (GymId, null, null, null, false);
        await RunAsync(
            async () =>
            {
                font = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
                await ReadAgainAsync();
            },
            null);
    }

    private bool Has(GradeLevelRow row) => row.Id is { } id && Table?.Used.Contains(id) == true;

    private (Guid? Id, int At, int Drawn) KeyOf(GradeLevelRow row, int at) => (row.Id, at, drawn.GetValueOrDefault(at));

    private int? PlaceOf(Guid? id)
    {
        var at = id is null ? -1 : Rows.ToList().FindIndex(r => r.Id == id);
        return at < 0 ? null : at;
    }

    private void Redraw(int? at)
    {
        if (at is { } row)
        {
            drawn[row] = drawn.GetValueOrDefault(row) + 1;
        }
    }

    private async Task LoadAsync()
    {
        Table = await Levels.GetAsync(GymId);
        (Rows, proposed, Asked) = (GradeLevelDraft.Rows(Table), null, []);
        switching = switching && !Table.IsOn;
    }

    // Never throws: a table that cannot be read is not shown, and can be asked for again.
    private async Task ReadAgainAsync()
    {
        try
        {
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the levels of gym {GymId}", GymId);
            (Table, Rows, proposed, Asked, switching) = (null, [], null, [], false);
            (Error, ErrorRow) = (UnreadMessage, null);
        }
    }

    private Task ProposeAsync(IReadOnlyList<GradeLevelRow> rows, int? at) => RunAsync(
        async () =>
        {
            (proposed, Asked, askedRow) = (null, [], at);
            var changes = rows.Count > 0 ? await Levels.PreviewAsync(GymId, rows) : [];
            if (changes.Count == 0)
            {
                await SaveAsync(rows);
                return;
            }

            (proposed, Asked, Rows) = (rows, changes, rows);
        },
        at);

    private async Task SaveAsync(IReadOnlyList<GradeLevelRow> rows)
    {
        await Levels.SaveAsync(GymId, rows, Table!.Stamp);
        await ReadAgainAsync();
    }

    // One change at a time, and none while switching on. A refused one is said at its row and leaves the table as stored.
    private async Task RunAsync(Func<Task> change, int? at)
    {
        if (busy || (switching && at is not null))
        {
            return;
        }

        (busy, Error, ErrorRow) = (true, null, null);
        var id = at is { } row && row < Rows.Count ? Rows[row].Id : null;
        try
        {
            await change();
        }
        catch (Exception ex)
        {
            var refused = ActionErrorText.Describe(ex, Logger, "Nothing was changed", wallId: null);
            Error = refused;
            await ReadAgainAsync();

            // At the row, wherever it is now; at the top where it is gone, or the whole table is another one.
            ErrorRow = Error == refused && ex.Message != GymGradeLevelService.ChangedMessage ? PlaceOf(id) : null;
            Redraw(ErrorRow ?? at);
        }
        finally
        {
            busy = false;
        }
    }
}
