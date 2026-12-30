// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Renames, closes and resets a section. The services check who asks.</summary>
public partial class SectionManage
{
    private Guid shown;
    private bool busy;

    /// <summary>Gets or sets the section with the boulders that stand there now.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderList Section { get; set; } = null!;

    /// <summary>Gets or sets a value indicating whether it stands open, without a fold of its own.</summary>
    [Parameter]
    public bool Bare { get; set; }

    /// <summary>Gets or sets what is called when something changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Gets or sets the name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets what happened, where the page alone does not show it.</summary>
    internal string? Said { get; private set; }

    [Inject]
    private IGymSectionService Sections { get; set; } = null!;

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ILogger<SectionManage> Logger { get; set; } = null!;

    /// <summary>Asked before every boulder goes to the archive.</summary>
    internal static string ResetQuestion(int boulders) =>
        $"Is everything here off the wall? {(boulders == 1 ? "The boulder goes" : $"All {boulders} boulders go")} to the archive, with what people logged and wrote. "
        + $"If that was a mistake, you can undo it here for {SectionBoulderService.UndoResetDays} days.";

    /// <summary>Asked before what went with the last reset comes back.</summary>
    internal static string UndoResetQuestion(int boulders) =>
        $"Bring back {(boulders == 1 ? "the boulder" : $"the {boulders} boulders")} that went with the last reset? What was added since then stays.";

    /// <summary>Saves the name.</summary>
    internal Task RenameAsync() => RunAsync(() => Sections.RenameAsync(Section.SectionId, Name), "The name was not saved");

    /// <summary>Closes the section or opens it again.</summary>
    internal Task CloseAsync(bool close) =>
        RunAsync(() => Sections.SetArchivedAsync(Section.SectionId, close), close ? "The section was not closed" : "The section was not opened");

    /// <summary>Archives every boulder.</summary>
    internal Task ResetAsync() => RunAsync(() => Boulders.ResetAsync(Section.SectionId), "The section was not reset");

    /// <summary>Brings back what went with the last reset.</summary>
    internal Task UndoResetAsync(SectionLastReset reset) => RunAsync(
        async () => Said = SectionPage.Said(await Boulders.UndoResetAsync(Section.SectionId, reset.At)),
        "The reset was not undone");

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // What is typed stays while the page reads itself again.
        if (shown != Section.SectionId)
        {
            (shown, Name, Error, Said) = (Section.SectionId, Section.Name, null, null);
        }
    }

    private async Task RunAsync(Func<Task> change, string failed)
    {
        if (busy)
        {
            return;
        }

        (busy, Error, Said) = (true, null, null);
        try
        {
            await change();
            await OnChanged.InvokeAsync();
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, failed, wallId: null);
        }
        finally
        {
            busy = false;
        }
    }
}
