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

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the section with the boulders that stand there now.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderList Section { get; set; } = null!;

    /// <summary>Gets or sets what is called when something changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Gets or sets the name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymSectionService Sections { get; set; } = null!;

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ILogger<SectionManage> Logger { get; set; } = null!;

    /// <summary>Asked before every boulder goes to the archive.</summary>
    internal static string ResetQuestion(int boulders) =>
        $"Is everything here off the wall? {(boulders == 1 ? "The boulder goes" : $"All {boulders} boulders go")} to the archive, with what people logged and wrote. "
        + "You can bring them back only one by one.";

    /// <summary>Saves the name.</summary>
    internal Task RenameAsync() => RunAsync(() => Sections.RenameAsync(Section.SectionId, Name), "The name was not saved");

    /// <summary>Closes the section or opens it again.</summary>
    internal Task CloseAsync(bool close) =>
        RunAsync(() => Sections.SetArchivedAsync(Section.SectionId, close), close ? "The section was not closed" : "The section was not opened");

    /// <summary>Archives every boulder.</summary>
    internal Task ResetAsync() => RunAsync(() => Boulders.ResetAsync(Section.SectionId), "The section was not reset");

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        // What is typed stays while the page reads itself again.
        if (shown != Section.SectionId)
        {
            (shown, Name, Error) = (Section.SectionId, Section.Name, null);
        }
    }

    private async Task RunAsync(Func<Task> change, string failed)
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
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
