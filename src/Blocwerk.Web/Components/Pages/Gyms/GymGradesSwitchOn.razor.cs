// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The questions asked before a gym's levels are switched on. Nothing is stored until the last button.</summary>
public partial class GymGradesSwitchOn
{
    /// <summary>Said when the list was made to a table that has changed since.</summary>
    internal const string StaleMessage = "The levels were changed meanwhile, so the list was dropped. Choose again.";

    private readonly Dictionary<Guid, Guid> corrections = [];
    private string? seen;
    private bool exact;
    private bool busy;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the table as it was read.</summary>
    [Parameter]
    [EditorRequired]
    public GymGradeTable Table { get; set; } = null!;

    /// <summary>Gets or sets a value indicating whether grades are written on the Font scale.</summary>
    [Parameter]
    public bool Font { get; set; } = true;

    /// <summary>Gets or sets what is called when the levels are on, or the question was cancelled.</summary>
    [Parameter]
    public EventCallback OnDone { get; set; }

    /// <summary>Gets or sets what is called when the table is not the one read any more, so it is read again.</summary>
    [Parameter]
    public EventCallback OnStale { get; set; }

    /// <summary>Gets the standing boulders with what they get; null until exact or rough is chosen.</summary>
    internal IReadOnlyList<SwitchOnBoulder>? Boulders { get; private set; }

    /// <summary>Gets why the list was dropped.</summary>
    internal string? Note { get; private set; }

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    // What changes comes first; what keeps its grade is folded away. Picking another level does not move a row.
    private IReadOnlyList<SwitchOnRow> Changing => Shown(changes: true);

    private IReadOnlyList<SwitchOnRow> Keeping => Shown(changes: false);

    // Said of the folded ones as they are now: another level picked can change one of them.
    private string Folded
    {
        get
        {
            var changed = Keeping.Count(r => r.Before != r.After);
            var kept = Keeping.Count - changed;
            var said = $"{kept} {(kept == 1 ? "keeps its grade" : "keep their grade")}";
            return changed == 0 ? said : $"{said}, {changed} changed by your choice";
        }
    }

    [Inject]
    private IGymGradeLevelService Levels { get; set; } = null!;

    [Inject]
    private ILogger<GymGradesSwitchOn> Logger { get; set; } = null!;

    /// <summary>Shows what switching on would do.</summary>
    internal Task ChooseAsync(bool gradesAreExact) => RunAsync(async () =>
    {
        (exact, Note) = (gradesAreExact, null);
        corrections.Clear();
        seen = Table.Stamp;
        Boulders = await Levels.PreviewSwitchOnAsync(GymId, gradesAreExact);
    });

    /// <summary>Gives one boulder another level.</summary>
    internal void Correct(SwitchOnBoulder boulder, string? level)
    {
        if (!Guid.TryParse(level, out var picked))
        {
            return;
        }

        if (picked == boulder.LevelId)
        {
            corrections.Remove(boulder.Id);
        }
        else
        {
            corrections[boulder.Id] = picked;
        }
    }

    /// <summary>Switches the levels on as shown.</summary>
    internal Task SwitchOnAsync() => RunAsync(async () =>
    {
        try
        {
            await Levels.SwitchOnAsync(GymId, exact, seen!, corrections);
        }
        catch (UserFacingException ex) when (ex.Message == GymGradeLevelService.ChangedMessage)
        {
            Drop();
            await OnStale.InvokeAsync();
            return;
        }

        await OnDone.InvokeAsync();
    });

    /// <summary>The grade a boulder has after switching on, as shown.</summary>
    internal string After(SwitchOnBoulder boulder)
    {
        var grade = !boulder.GradeStays && corrections.TryGetValue(boulder.Id, out var level)
            ? Table.Levels.FirstOrDefault(l => l.Id == level)?.CountsAs
            : boulder.NewGrade;
        return Written(grade);
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (Boulders is not null && Table.Stamp != seen)
        {
            Drop();
        }
    }

    private void Drop()
    {
        (Boulders, Note) = (null, StaleMessage);
        corrections.Clear();
    }

    private string Written(string? grade) => grade is null ? "no grade" : GradeWords.Of(grade, Font);

    // By section, then the easier first.
    private IReadOnlyList<SwitchOnRow> Shown(bool changes) => (Boulders ?? [])
        .Where(b => Written(b.Grade) != Written(b.NewGrade) == changes)
        .OrderBy(b => b.SectionName, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(b => Array.IndexOf(GradeScale.FontGrades, b.Grade))
        .ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
        .Select(b => new SwitchOnRow(b, Written(b.Grade), After(b), corrections.GetValueOrDefault(b.Id, b.LevelId), Offered(b)))
        .ToList();

    // A retired level is only for the boulder that has it.
    private IReadOnlyList<GymGradeLevel> Offered(SwitchOnBoulder boulder) =>
        Table.Levels.Where(l => !l.IsRetired || l.Id == boulder.LevelId).ToList();

    private async Task RunAsync(Func<Task> step)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await step();
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "Nothing was changed", wallId: null);
        }
        finally
        {
            busy = false;
        }
    }
}
