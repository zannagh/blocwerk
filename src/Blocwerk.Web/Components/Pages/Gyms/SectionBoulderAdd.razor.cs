// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// Adds boulders to a section, one after the other: colour, grade, add, next. Before one is added it shows what stands there
/// already that could be the same.
/// </summary>
public partial class SectionBoulderAdd
{
    // More would hide the grades behind the bar on a phone.
    private const int SimilarShown = 2;

    private readonly List<SectionBoulderView> added = [];
    private SectionBoulderList? section;
    private SectionBoulderForm? form;
    private SectionSpot? spot;
    private bool preferFont = true;
    private bool loading = true;
    private bool busy;

    // Counts the questions for similar ones: an answer that was overtaken is dropped.
    private int asked;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the section of the route.</summary>
    [Parameter]
    public Guid SectionId { get; set; }

    /// <summary>Gets the ones there that could be the same.</summary>
    internal IReadOnlyList<SectionBoulderView> Similar { get; private set; } = [];

    /// <summary>Gets what was added on this page, the latest first.</summary>
    internal IReadOnlyList<SectionBoulderView> Added => added;

    /// <summary>Gets what was added last, until the next one is picked.</summary>
    internal string? Said { get; private set; }

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    // What hangs there now, with what was added on this page.
    private IReadOnlyList<SectionBoulderView> Others =>
        [.. added.Concat(section?.Boulders ?? []).Where(b => !b.IsArchived && !b.IsTakenDown).DistinctBy(b => b.Id)];

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ISectionStyleService Styles { get; set; } = null!;

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderAdd> Logger { get; set; } = null!;

    /// <summary>The address of the page.</summary>
    internal static string Href(Guid gymId, Guid sectionId) => $"{SectionPage.Href(gymId, sectionId)}/add";

    /// <summary>Looks for boulders that could be the same, once colour and grade or level are there.</summary>
    /// <returns>A task that completes when they are shown.</returns>
    internal async Task LookAsync()
    {
        var mine = ++asked;
        Said = null;
        IReadOnlyList<SectionBoulderView> found = [];
        if (form is { Color: { } color, Grade: { } grade })
        {
            try
            {
                found = await Boulders.SimilarAsync(SectionId, grade, color, form.LevelId);
            }
            catch (Exception ex)
            {
                // Only the hint is missing; adding says what is wrong, if anything is.
                Logger.LogWarning(ex, "Similar boulders of section {SectionId} were not read", SectionId);
            }
        }

        if (mine == asked)
        {
            Similar = found;
        }
    }

    /// <summary>Adds the boulder and empties the form for the next one.</summary>
    /// <returns>A task that completes when it is saved or refused.</returns>
    internal async Task AddAsync()
    {
        // The disabled button reaches the phone a round trip late: a second tap in that time adds no second boulder.
        if (busy || form?.IsComplete != true)
        {
            return;
        }

        (busy, Error, Said) = (true, null, null);
        try
        {
            var said = form.Said;
            var boulder = await Boulders.AddAsync(SectionId, form.Input());
            added.Insert(0, boulder);
            form.Next();
            asked++;
            (Similar, Said) = ([], $"Added: {boulder.Name}, {new GradeReader(preferFont).Of(boulder.Grade, boulder.Level)}");
            await SayAsync(boulder.Id, said);
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "The boulder was not added", wallId: null, ActionErrorText.TryAgain);
            if (ex.Message == GymGradeLevelService.ChangedMessage)
            {
                section = await Boulders.ListAsync(SectionId);
                (asked, Similar) = (asked + 1, []);
            }
        }
        finally
        {
            busy = false;
        }
    }

    // The boulder is added by now: a vote that fails is said, and the next one goes on.
    private async Task SayAsync(Guid boulderId, SectionStyleChoice said)
    {
        if (said.IsEmpty)
        {
            return;
        }

        try
        {
            await Styles.VoteAsync(boulderId, said.Styles, said.HoldTypes);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "What boulder {BoulderId} is like was not saved", boulderId);
            Error = "Added, but what it is like was not saved. You can say it on its page.";
        }
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        try
        {
            var found = await Boulders.ListAsync(SectionId);
            section = found?.GymId == GymId ? found : null;
            spot = section?.MayAdd == true ? await SectionSpot.ReadAsync(Maps, GymId, SectionId, Logger) : null;
            preferFont = (await CurrentUser.GetCurrentUserAsync()).PreferFontGrades;
        }
        catch (UnauthorizedAccessException)
        {
            section = null;
        }

        loading = false;
    }
}
