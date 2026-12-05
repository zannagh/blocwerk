// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.WallTraining;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.WallTraining;

public partial class TrainingAreaEditor
{
    private static readonly TrainingAreaKind[] Kinds = [TrainingAreaKind.Volume, TrainingAreaKind.Ignore, TrainingAreaKind.Checked];

    private List<TrainingArea> areas = [];
    private ElementReference surface;
    private DotNetObjectReference<TrainingAreaEditor>? self;
    private TrainingAreaKind drawKind = TrainingAreaKind.Checked;
    private TrainingIgnoreReason drawReason = TrainingIgnoreReason.Person;
    private bool wholeImageChecked;
    private bool dirty;
    private bool saving;
    private TrainingLabels? shown;

    [Parameter]
    [EditorRequired]
    public TrainingLabels Labels { get; set; } = TrainingLabels.Empty;

    [Parameter]
    public bool Editable { get; set; }

    [Parameter]
    [EditorRequired]
    public string PhotoUrl { get; set; } = string.Empty;

    /// <summary>Saves the areas and the whole-image statement; true when saved.</summary>
    [Parameter]
    public Func<IReadOnlyList<TrainingArea>, bool, Task<bool>>? OnSave { get; set; }

    /// <summary>True while drawn or changed areas are not saved yet.</summary>
    public bool HasUnsavedChanges => dirty;

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(shown, Labels))
        {
            shown = Labels;
            areas = [.. Labels.Areas];
            wholeImageChecked = Labels.WholeImageChecked;
            dirty = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && RendererInfo.IsInteractive)
        {
            self = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("wallTraining.drawBoxes", surface, self);
        }
    }

    [JSInvokable]
    public void BoxDrawn(double x0, double y0, double x1, double y1)
    {
        if (!Editable)
        {
            return;
        }

        areas.Add(new TrainingArea
        {
            Id = Guid.NewGuid(),
            Kind = drawKind,
            Reason = drawKind == TrainingAreaKind.Ignore ? drawReason : null,
            Points = TrainingArea.Box(x0, y0, x1, y1),
        });
        dirty = true;
        StateHasChanged();
    }

    private void Remove(TrainingArea area)
    {
        areas.Remove(area);
        dirty = true;
    }

    private void Recheck(TrainingArea area)
    {
        areas[areas.IndexOf(area)] = area with { NeedsCheck = false };
        dirty = true;
    }

    /// <summary>The pre-deploy save: drawn or changed areas are saved now.</summary>
    public async Task<Blocwerk.Web.State.EditFlushOutcome> FlushAsync()
    {
        if (!dirty || saving)
        {
            // Nothing drawn, or the owner's own save is under way and carries it.
            return Blocwerk.Web.State.EditFlushOutcome.NothingToSave;
        }

        await SaveAsync();
        return dirty ? Blocwerk.Web.State.EditFlushOutcome.NotSaved : Blocwerk.Web.State.EditFlushOutcome.SavedOnServer;
    }

    private async Task SaveAsync()
    {
        if (saving || OnSave is null)
        {
            return;
        }

        saving = true;
        try
        {
            if (await OnSave([.. areas], wholeImageChecked))
            {
                dirty = false;
            }
        }
        finally
        {
            saving = false;
        }
    }

    private static string Points(TrainingArea area) =>
        string.Join(' ', area.Points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.#####},{p.Y:0.#####}")));

    private static string KindClass(TrainingAreaKind kind) => kind switch
    {
        TrainingAreaKind.Volume => "kind-volume",
        TrainingAreaKind.Ignore => "kind-ignore",
        _ => "kind-checked",
    };

    private static string KindName(TrainingAreaKind kind) => kind switch
    {
        TrainingAreaKind.Volume => "Volume",
        TrainingAreaKind.Ignore => "Ignore",
        _ => "Checked",
    };

    private static string ReasonName(TrainingIgnoreReason reason) => reason switch
    {
        TrainingIgnoreReason.Person => "a person",
        TrainingIgnoreReason.Mat => "a mat",
        TrainingIgnoreReason.FarWall => "another wall",
        TrainingIgnoreReason.Blurred => "blurred",
        _ => "other",
    };

    public void Dispose() => self?.Dispose();
}
