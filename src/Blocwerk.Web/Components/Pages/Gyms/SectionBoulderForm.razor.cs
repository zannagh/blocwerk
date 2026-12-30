// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The fields of a boulder in a section, for adding one and for changing one. It saves nothing itself.</summary>
public partial class SectionBoulderForm
{
    private string? color;
    private GradeChoice grade = new(null);
    private bool gradePicked;

    // Null in a gym that grades in Font or V.
    private LevelChoice? choice;
    private IReadOnlyList<GymGradeLevel>? choiceFrom;
    private bool font = true;
    private bool moreOpen;
    private SectionBoulderPlace? place;
    private bool placeTouched;

    // Null until touched.
    private BoulderStyle? styles;
    private BoulderHoldType? holdTypes;

    /// <summary>Gets or sets the boulder to change; null for a new one.</summary>
    [Parameter]
    public SectionBoulderView? Of { get; set; }

    /// <summary>Gets or sets a value indicating whether the grades open on the Font scale, else on the V scale.</summary>
    [Parameter]
    public bool PreferFont { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the reader sees the gym's levels, else grades on their scale.</summary>
    [Parameter]
    public bool SeesLevels { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the grade can be picked: always for a new boulder, later by the gym's team.</summary>
    [Parameter]
    public bool GradeIsOpen { get; set; } = true;

    /// <summary>Gets or sets the gym's levels to pick from while its own grades are on; null for plain grades.</summary>
    [Parameter]
    public IReadOnlyList<GymGradeLevel>? Levels { get; set; }

    /// <summary>Gets or sets a value indicating whether an exact grade can be picked beside the level: by the people who run the gym.</summary>
    [Parameter]
    public bool MayBeExact { get; set; }

    /// <summary>Gets or sets a value indicating whether whoever fills this in set the boulder: a new one then opens on today.</summary>
    [Parameter]
    public bool DayIsKnown { get; set; }

    /// <summary>Gets or sets a value indicating whether the gym's word on styles and hold types is entered: by the people who run it.</summary>
    [Parameter]
    public bool NamesTags { get; set; }

    /// <summary>Gets or sets a value indicating whether a climber says what a new boulder is like, three at most.</summary>
    [Parameter]
    public bool SaysTags { get; set; }

    /// <summary>Gets or sets a value indicating whether something is being saved.</summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>Gets or sets the section on the published map; null when it is not drawn there: then no place is asked for.</summary>
    [Parameter]
    public SectionSpot? Spot { get; set; }

    /// <summary>Gets or sets the boulders that hang in the section, without this one: dots on the map.</summary>
    [Parameter]
    public IReadOnlyList<SectionBoulderView> Others { get; set; } = [];

    /// <summary>Gets or sets what is called when the colour, the grade or the level was picked.</summary>
    [Parameter]
    public EventCallback OnPicked { get; set; }

    /// <summary>Gets a value indicating whether colour and grade or level are there, which is all a new boulder needs.</summary>
    internal bool IsComplete => color is not null && (Of is not null || Grade is not null);

    /// <summary>Gets the colour's key, or null.</summary>
    internal string? Color => color;

    /// <summary>Gets the grade as it would be saved, or null; with a level only, the one that counts as.</summary>
    internal string? Grade => choice is null ? grade.ToSave(font) : choice.CountsAs;

    /// <summary>Gets the level the boulder would have, or null.</summary>
    internal Guid? LevelId => choice?.LevelId;

    /// <summary>Gets or sets the day it was set.</summary>
    internal DateOnly? SetOn { get; set; }

    /// <summary>Gets or sets the name as typed.</summary>
    internal string? Name { get; set; }

    /// <summary>Gets or sets the rule as typed.</summary>
    internal string? Rule { get; set; }

    /// <summary>Gets the place on the map, or null.</summary>
    internal SectionBoulderPlace? Place => place;

    /// <summary>Gets what a climber says it is like; empty for anybody else.</summary>
    internal SectionStyleChoice Said => SaysTags ? new(Styles, HoldTypes) : StyleTags.None;

    private BoulderStyle Styles => styles ?? Of?.Tags?.Styles ?? BoulderStyle.None;

    private BoulderHoldType HoldTypes => holdTypes ?? Of?.Tags?.HoldTypes ?? BoulderHoldType.None;

    /// <summary>What was entered. Of a boulder that is changed, the grade and the level go along only when picked here, and the place and the gym's styles only when touched.</summary>
    /// <returns>The input for the service.</returns>
    internal SectionBoulderInput Input() => new(
        choice is not null ? choice.GradeToSend : Of is null || gradePicked ? Grade : null, color!, Name, SetOn, Rule, placeTouched ? new SectionBoulderPlaceChange(place) : null,
        NamesTags ? styles : null, NamesTags ? holdTypes : null, choice?.LevelToSend);

    /// <summary>Empties the form for the next boulder of the same set: the day and the scale stay.</summary>
    internal void Next() => (color, grade, gradePicked, choice, Name, Rule, place, placeTouched, styles, holdTypes) =
        (null, new GradeChoice(null), false, NewChoice(), null, null, null, false, null, null);

    /// <summary>Sets the place, or takes it off the map.</summary>
    internal void Put(SectionBoulderPlace? to) => (place, placeTouched) = (to, true);

    /// <summary>Sets the styles and hold types.</summary>
    internal void Tag(BoulderStyle newStyles, BoulderHoldType newHoldTypes) => (styles, holdTypes) = (newStyles, newHoldTypes);

    /// <summary>Picks the colour.</summary>
    internal Task PickColorAsync(string key)
    {
        color = key;
        return OnPicked.InvokeAsync();
    }

    /// <summary>Picks the grade, as the scale shown writes it.</summary>
    internal Task PickGradeAsync(string picked)
    {
        grade.Pick(picked);
        gradePicked = true;
        return OnPicked.InvokeAsync();
    }

    /// <summary>Shows the other scale. That alone changes no grade.</summary>
    internal void SwitchScale(bool toFont) => font = toFont;

    /// <inheritdoc/>
    protected override void OnInitialized()
    {
        font = PreferFont;
        (choice, choiceFrom) = (NewChoice(), Levels);
        if (Of is not { } boulder)
        {
            SetOn = DayIsKnown ? DateOnly.FromDateTime(DateTime.UtcNow) : null;
            return;
        }

        (color, grade, SetOn, Rule) = (boulder.HoldColor, new GradeChoice(boulder.Grade), boulder.SetOn, boulder.Rule);

        // One called by its colour has no name of its own to change.
        Name = boulder.HoldColor is { } key && boulder.Name == SectionColors.Name(key) ? null : boulder.Name;
        moreOpen = Name is not null || Rule is not null;

        // One outside the section as it is drawn now counts as none, and stays stored unless the place is touched.
        place = boulder.Place is { } at && Spot is not null && GymMapShape.Contains(Spot.Shape, at.X, at.Y) ? at : null;
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // Read again after "the levels changed": what was picked of the old ones is gone, the rest of the form stays.
        if (!ReferenceEquals(choiceFrom, Levels))
        {
            (choice, choiceFrom) = (NewChoice(), Levels);
        }
    }

    private LevelChoice? NewChoice() => Levels is null ? null : new LevelChoice(Levels, Of?.Level, Of?.Grade);
}
