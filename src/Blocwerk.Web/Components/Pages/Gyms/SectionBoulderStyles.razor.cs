// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// The styles and hold types of a gym's boulder on its page. <see cref="ISectionStyleService"/> decides who votes and who
/// hides; a tap shows at once and goes back when it is refused.
/// </summary>
public partial class SectionBoulderStyles
{
    private SectionBoulderDetail? seen;

    // The reader's vote as tapped, until the page has read it again.
    private SectionStyleChoice? pending;

    // What the gym hides as last saved, until the page has read it again: the next one adds to it.
    private SectionStyleChoice? hiding;
    private bool open;
    private bool busy;
    private string? error;

    /// <summary>Gets or sets the boulder as the page read it.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderDetail Detail { get; set; } = null!;

    /// <summary>Gets or sets what reads the boulder again after something was saved.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    [Inject]
    private ISectionStyleService Styles { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderStyles> Logger { get; set; } = null!;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    private SectionStyleChoice Named => Detail.Boulder.Tags is { } t ? new(t.Styles, t.HoldTypes) : StyleTags.None;

    private IReadOnlyList<SectionStyleChoice> GymSays => [.. StyleTags.Split(Named)];

    // What the gym has named since is no longer part of the vote, and takes none of its three.
    private SectionStyleChoice Saved => StyleTags.Without(Detail.MyStyles ?? StyleTags.None, Named);

    private SectionStyleChoice Mine => pending ?? Saved;

    private bool Full => Mine.Count >= SectionStyleChoice.Most;

    private IReadOnlyList<SectionStyleChoice> Voted => Detail.Boulder.Tags is not { } t ? [] :
    [
        .. t.VotedStyles.Select(v => StyleTags.None with { Styles = v.Style })
            .Concat(t.VotedHoldTypes.Select(v => StyleTags.None with { HoldTypes = v.HoldType }))
            .Where(tag => !StyleTags.Has(Hidden, tag)),
    ];

    // Styles first, the most named first; the reader's own that the gym hides stays, so that it can be taken back.
    private IReadOnlyList<SectionStyleChoice> Listed =>
    [
        .. StyleTags.Split(new(BoulderStyles.Mask, BoulderHoldTypes.Mask))
            .Where(tag => !StyleTags.Has(Named, tag) && (CountOf(tag) > 0 || (Detail.MaySayStyles && StyleTags.Has(Mine, tag))))
            .OrderBy(tag => tag.Styles == 0)
            .ThenByDescending(CountOf),
    ];

    private IEnumerable<(string Caption, IReadOnlyList<SectionStyleChoice> Tags)> Offered
    {
        get
        {
            var listed = Listed;
            var rest = StyleTags.Split(new(BoulderStyles.Mask, BoulderHoldTypes.Mask))
                .Where(tag => !StyleTags.Has(Named, tag) && !listed.Contains(tag))
                .ToLookup(tag => tag.Styles != 0);
            return new[] { ("Styles", true), ("Hold types", false) }
                .Where(g => rest[g.Item2].Any())
                .Select(g => (g.Item1, (IReadOnlyList<SectionStyleChoice>)[.. rest[g.Item2]]));
        }
    }

    private bool LogFirst => !Detail.MaySayStyles && Detail is { MayTakePart: true, SectionIsArchived: false, Boulder.IsArchived: false };

    private SectionStyleChoice Hidden => hiding ?? Detail.HiddenStyles ?? StyleTags.None;

    private bool MayHide => Detail.HiddenStyles is not null && Detail.MayTakePart && (Voted.Count > 0 || !Hidden.IsEmpty);

    // What the reader said that no chip above can take back: the gym has named it since, or they may not vote any more.
    private IReadOnlyList<SectionStyleChoice> Left => Detail.MyStyles is not { } said ? [] :
        [.. StyleTags.Split(said).Where(tag => !Detail.MaySayStyles || StyleTags.Has(Named, tag))];

    private bool Shows => Left.Count > 0 || !Named.IsEmpty || Listed.Count > 0 || Detail.MaySayStyles || LogFirst || MayHide;

    /// <summary>Joins in on a tag, or leaves it; a second tap while saving does nothing.</summary>
    /// <param name="tag">A single style or hold type.</param>
    /// <returns>A task that completes when the page shows it.</returns>
    internal Task VoteAsync(SectionStyleChoice tag)
    {
        if (busy || (Full && !StyleTags.Has(Mine, tag)))
        {
            return Task.CompletedTask;
        }

        var choice = StyleTags.Toggle(Mine, tag);
        pending = choice;
        return SaveAsync(() => Styles.VoteAsync(Detail.Boulder.Id, choice.Styles, choice.HoldTypes));
    }

    /// <summary>Takes back what no chip can: all of the vote, or for somebody who still votes only what the gym has named since.</summary>
    /// <returns>A task that completes when the page shows it.</returns>
    internal Task TakeBackAsync()
    {
        if (busy)
        {
            return Task.CompletedTask;
        }

        var rest = Detail.MaySayStyles ? Saved : StyleTags.None;
        return SaveAsync(() => Styles.VoteAsync(Detail.Boulder.Id, rest.Styles, rest.HoldTypes));
    }

    /// <summary>Stops showing a voted tag on this boulder.</summary>
    /// <param name="tag">A single style or hold type.</param>
    /// <returns>A task that completes when the page shows it.</returns>
    internal Task HideAsync(SectionStyleChoice tag) => SetHiddenAsync(StyleTags.With(Hidden, tag));

    /// <summary>Shows a hidden tag again.</summary>
    /// <param name="tag">A single style or hold type.</param>
    /// <returns>A task that completes when the page shows it.</returns>
    internal Task ShowAsync(SectionStyleChoice tag) => SetHiddenAsync(StyleTags.Without(Hidden, tag));

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(seen, Detail))
        {
            (seen, pending, hiding) = (Detail, null, null);
        }
    }

    // The number as the page read it, with the reader's own tap on it.
    private int CountOf(SectionStyleChoice tag)
    {
        var tags = Detail.Boulder.Tags;
        var read = tags?.VotedStyles.FirstOrDefault(v => v.Style == tag.Styles)?.Count
            ?? tags?.VotedHoldTypes.FirstOrDefault(v => v.HoldType == tag.HoldTypes)?.Count
            ?? 0;
        var (was, now) = (StyleTags.Has(Saved, tag), StyleTags.Has(Mine, tag));
        return was == now ? read : Math.Max(0, read + (now ? 1 : -1));
    }

    private Task SetHiddenAsync(SectionStyleChoice hidden) =>
        busy ? Task.CompletedTask : SaveAsync(async () =>
        {
            await Styles.HideAsync(Detail.Boulder.Id, hidden.Styles, hidden.HoldTypes);
            hiding = hidden;
        });

    private async Task SaveAsync(Func<Task> save)
    {
        (busy, error) = (true, null);
        try
        {
            await save();
        }
        catch (Exception ex)
        {
            (busy, pending) = (false, null);
            error = ActionErrorText.Describe(ex, Logger, "That was not saved", wallId: null, ActionErrorText.TryAgain);
            return;
        }

        try
        {
            await OnChanged.InvokeAsync();
        }
        catch (Exception ex)
        {
            // It is saved; only the page is old, and the chip stays as tapped.
            Logger.LogWarning(ex, "Boulder {BoulderId} could not be read again", Detail.Boulder.Id);
        }

        busy = false;
    }
}
