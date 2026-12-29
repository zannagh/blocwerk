// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The questions asked before a gym's levels are switched on. Nothing is stored until the last button.</summary>
public partial class GymGradesSwitchOn
{
    private readonly Dictionary<Guid, Guid> corrections = [];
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

    /// <summary>Gets the standing boulders with what they get; null until exact or rough is chosen.</summary>
    internal IReadOnlyList<SwitchOnBoulder>? Boulders { get; private set; }

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymGradeLevelService Levels { get; set; } = null!;

    [Inject]
    private ILogger<GymGradesSwitchOn> Logger { get; set; } = null!;

    /// <summary>Shows what switching on would do.</summary>
    internal Task ChooseAsync(bool gradesAreExact) => RunAsync(async () =>
    {
        exact = gradesAreExact;
        corrections.Clear();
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
        await Levels.SwitchOnAsync(GymId, exact, Table.Stamp, corrections);
        await OnDone.InvokeAsync();
    });

    /// <summary>The grade a boulder has after switching on, as shown.</summary>
    internal string After(SwitchOnBoulder boulder)
    {
        var grade = !exact && corrections.TryGetValue(boulder.Id, out var level)
            ? Table.Levels.First(l => l.Id == level).CountsAs
            : boulder.NewGrade;
        return grade is null ? "no grade" : GradeWords.Of(grade, Font);
    }

    private string Before(SwitchOnBoulder boulder) => boulder.Grade is { } grade ? GradeWords.Of(grade, Font) : "no grade";

    private Guid LevelOf(SwitchOnBoulder boulder) => corrections.GetValueOrDefault(boulder.Id, boulder.LevelId);

    // A retired level is only for the boulder that has it.
    private IEnumerable<GymGradeLevel> Offered(SwitchOnBoulder boulder) =>
        Table.Levels.Where(l => !l.IsRetired || l.Id == boulder.LevelId);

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
