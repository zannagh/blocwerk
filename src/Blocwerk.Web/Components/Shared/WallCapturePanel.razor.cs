using Blocwerk.Core.Capture;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Code-behind of the capture upload: one draft per admin and wall, photos stored on upload, then handed to the
/// background pipeline, which always measures the wall from the photos' features.
/// </summary>
public partial class WallCapturePanel
{
    private Guid loadedWallId;
    private bool configured;
    private bool busy;
    private bool confirmDiscard;
    private string? uploadStatus;
    private List<string> errors = [];
    private WallCaptureDraft? draft;
    private string? notes;
    private SplatQuality splatQuality = SplatQuality.High;
    private bool ultraAvailable;
    private WallCaptureStatusList? statusList;

    [Parameter]
    public Guid WallId { get; set; }

    /// <summary>Raised when a capture finished and a new model became active.</summary>
    [Parameter]
    public EventCallback OnModelActivated { get; set; }

    /// <summary>Raised with the panel id when a capture photo was staged as a new panel.</summary>
    [Parameter]
    public EventCallback<Guid> OnPanelStaged { get; set; }

    /// <summary>Raised with the chosen capture photos to start a full wall update with.</summary>
    [Parameter]
    public EventCallback<IReadOnlyList<CaptureUpdatePhoto>> OnStartWallUpdate { get; set; }

    /// <summary>Raised when the admin follows the link to where panel photos are managed.</summary>
    [Parameter]
    public EventCallback OnShowPanels { get; set; }

    [Inject]
    private IWallCaptureService Captures { get; set; } = default!;

    [Inject]
    private ILogger<WallCapturePanel> Logger { get; set; } = default!;

    [Inject]
    private WallCapturePipelineOptions PipelineOptions { get; set; } = default!;

    [Inject]
    private Blocwerk.Core.Runners.SplatQualityOffer QualityOffer { get; set; } = default!;

    private long MaxPhotoMb => PipelineOptions.MaxPhotoBytes / (1024 * 1024);

    // Loaded per wall here, not in OnInitializedAsync: the wall page is retained across walls.
    protected override async Task OnParametersSetAsync()
    {
        if (WallId == loadedWallId)
        {
            return;
        }

        loadedWallId = WallId;
        configured = Captures.IsComputeConfigured;
        errors = [];
        draft = null;
        confirmDiscard = false;
        ultraAvailable = false;
        if (configured)
        {
            await RunAsync(async () =>
            {
                // Ultra only when a 3D runner (or the splat worker) can really train it.
                ultraAvailable = Captures.IsSplatConfigured && await QualityOffer.UltraAvailableAsync(WallId, CancellationToken.None);
                draft = await Captures.GetDraftAsync(WallId);
            });
        }
    }

    private async Task UploadAsync(InputFileChangeEventArgs e)
    {
        // GetMultipleFiles THROWS when more files were picked than the limit it is given (outside any
        // catch, so it would end the circuit): take them all and trim to the room left, saying so.
        var picked = e.GetMultipleFiles(Math.Max(e.FileCount, 1));
        await RunAsync(async () =>
        {
            draft ??= await Captures.CreateDraftAsync(WallId);
            var room = Math.Max(0, PipelineOptions.MaxPhotos - draft.Photos.Count);
            var selected = picked.Take(room).ToList();
            for (var i = 0; i < selected.Count; i++)
            {
                uploadStatus = $"Analysing photo {i + 1} of {selected.Count}…";
                StateHasChanged();
                await UploadOneAsync(selected[i]);
            }

            draft = await Captures.GetDraftAsync(WallId);
            if (picked.Count > room)
            {
                errors.Add(TooManyPhotosNote(picked.Count, room));
            }
        });
        uploadStatus = null;
    }

    private string TooManyPhotosNote(int picked, int room) => room == 0
        ? $"This capture already has {PipelineOptions.MaxPhotos} photos, the most it takes. Remove some before adding more."
        : $"A capture takes at most {PipelineOptions.MaxPhotos} photos, so only the first {room} of the {picked} you picked were added.";

    private async Task UploadOneAsync(IBrowserFile file)
    {
        if (file.Size > PipelineOptions.MaxPhotoBytes)
        {
            errors.Add($"{file.Name} is larger than {MaxPhotoMb} MB.");
            return;
        }

        try
        {
            await using var stream = file.OpenReadStream(PipelineOptions.MaxPhotoBytes);
            using var buffer = new MemoryStream((int)file.Size);
            await stream.CopyToAsync(buffer);
            await Captures.AddPhotoAsync(draft!.CaptureId, file.Name, buffer.ToArray(), CancellationToken.None);
        }
        catch (InvalidDataException ex)
        {
            // A corrupt image fails in the metadata stripper.
            Logger.LogWarning(ex, "Capture photo {FileName} could not be read", file.Name);
            errors.Add($"{file.Name}: this photo couldn't be read.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One bad file must not end the upload.
            errors.Add(ActionErrorText.Sentence(ex, Logger, $"{file.Name}: this photo couldn't be added. Try again.", WallId));
        }
    }

    private Task RemovePhotoAsync(Guid photoId) => RunAsync(async () =>
    {
        await Captures.RemovePhotoAsync(draft!.CaptureId, photoId);
        draft = await Captures.GetDraftAsync(WallId);
    });

    private async Task ReloadDraftAsync() => draft = await Captures.GetDraftAsync(WallId);

    /// <summary>Saves (or with null removes) the draft's measured distance for the feature solve's scale.</summary>
    private Task SetScaleAsync(CaptureScaleReference? reference) => RunAsync(async () =>
    {
        await Captures.SetScaleReferenceAsync(draft!.CaptureId, reference);
        await ReloadDraftAsync();
    });

    private Task DiscardAsync() => RunAsync(async () =>
    {
        confirmDiscard = false;
        await Captures.DiscardDraftAsync(draft!.CaptureId);
        draft = null;
        notes = null;
    });

    private Task StartAsync() => RunAsync(async () =>
    {
        var problems = await Captures.StartAsync(draft!.CaptureId, notes, splatQuality);
        if (problems.Count > 0)
        {
            errors.AddRange(problems);
            return;
        }

        draft = null;
        notes = null;
        if (statusList is not null)
        {
            await statusList.RefreshAsync();
        }
    });

    private async Task RunAsync(Func<Task> action)
    {
        // Every capture action goes through here, so a double tap never runs one twice.
        if (busy)
        {
            return;
        }

        busy = true;
        errors = [];
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            errors.Add(ActionErrorText.Sentence(ex, Logger, "That did not work. Try again.", WallId));
        }
        finally
        {
            busy = false;
        }
    }
}
