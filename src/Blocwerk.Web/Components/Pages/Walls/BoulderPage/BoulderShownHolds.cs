// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <summary>
/// Which state of the wall the boulder is shown on ("Now", or "Then") and its holds on it, with what the single photo
/// needs: its address, the framed region and the holds of the foot colour rule.
/// </summary>
internal sealed partial class BoulderShownHolds(
    IBoulderPageRoute route, IBoulderService boulders, IWallService walls, IWallPanelService panels, IAssetHashReader assetHashes,
    WallCacheState cache, ILogger logger)
{
    private List<Hold>? wallHolds;

    // The hashes of the two wall photos PhotoUrl can show, read from the database with the historic generation.
    private string? historicPhotoSha;

    public bool ShowHistoric { get; set; }

    /// <summary>Gets the generation the "Then" view renders, or null when there is nothing older to show.
    /// Resolved once per boulder load; see <see cref="ResolveHistoricGenerationAsync"/>.</summary>
    public int? HistoricGeneration { get; private set; }

    /// <summary>Gets the boulder's holds AS THE CURRENT VIEW DRAWS THEM: its own rows in "Now", and the same holds
    /// translated to the historic generation in "Then". Everything the overlay needs (ids, colours, panel ids) is derived
    /// from this one set so the two views can never disagree. See <see cref="ResolveRenderHoldsAsync"/>.</summary>
    public List<BoulderHoldAtGeneration> RenderHolds { get; private set; } = [];

    public HashSet<Guid> HoldIds { get; set; } = [];

    /// <summary>Gets how many of the boulder's holds the historic view could NOT translate onto the generation on screen
    /// (0 in "Now", and 0 whenever the translation was complete). Surfaced as a note: dropping a start or a top silently
    /// makes the boulder unclimbable as drawn.</summary>
    public int UntranslatedHoldCount { get; private set; }

    /// <summary>Gets the wall holds that count as footholds only because of the boulder's "feet of one colour only" rule,
    /// i.e. excluding the boulder's own holds.</summary>
    public List<Hold> ColorRuleHolds { get; private set; } = [];

    /// <summary>Gets the normalized wall-region rectangle the photo view is framed to (null = show the whole photo).</summary>
    public double[]? Frame { get; private set; }

    public string? LivePhotoSha { private get; set; }

    public string PhotoUrl => ShowHistoric && HistoricGeneration is { } g
        ? AssetUrls.WallPhoto(route.WallId, historicPhotoSha, route.ShareToken, g)
        : AssetUrls.WallPhoto(route.WallId, LivePhotoSha, route.ShareToken);

    /// <summary>
    /// Gets the boulder's own dedicated footholds (<see cref="HoldUsage.FootOnly"/>), drawn orange in the schematic. The
    /// "feet of one colour only" rule is not painted onto every matching wall hold; the info banner above the image says it.
    /// </summary>
    /// <remarks>Read off <see cref="RenderHolds"/> so the ids match the generation on screen.</remarks>
    public HashSet<Guid> FootHoldIds => RenderHolds
        .Where(bh => bh.Usage == HoldUsage.FootOnly)
        .Select(bh => bh.HoldId)
        .ToHashSet();

    // Another boulder, wall or share link. The frame and the colour rule stay until the next holds are read.
    public void Reset()
    {
        ShowHistoric = false;
        HistoricGeneration = null;
        (LivePhotoSha, historicPhotoSha) = (null, null);
        HoldIds = [];
        RenderHolds = [];
    }

    /// <summary>
    /// The "Then" toggle is offered whenever the boulder has an older state to show, and it renders
    /// THAT generation. Resolved once per load into <see cref="HistoricGeneration"/> — this gate
    /// MUST stay a pure field read: any query or permission call at render time runs through the
    /// viewer resolution, which throws for an anonymous share-link viewer and returns nothing for a
    /// signed-in non-member, so gating on one hid the toggle from exactly the viewers who can use it.
    /// </summary>
    public bool CanViewHistoric => route.Boulder != null && HistoricGeneration.HasValue;

    /// <summary>
    /// Resolves the generation the "Then" view shows, through the server rule that follows each
    /// hold's cross-generation ancestor. Needed because a hold CARRIED through a wall update is a new
    /// row stamped at the CURRENT generation: the boulder's own hold generations therefore do not
    /// reveal that it changed, and the old max-hold-generation gate hid the toggle on precisely the
    /// boulders flagged because a hold changed. Share-link viewers resolve it by token.
    /// <para>
    /// If the server cannot answer, fall back to the OLD max-hold-generation rule rather than hiding
    /// the toggle: a slightly wrong "Then" beats no "Then" at all.
    /// </para>
    /// </summary>
    public async Task ResolveHistoricGenerationAsync()
    {
        try
        {
            HistoricGeneration = await boulders.GetHistoricGenerationAsync(route.BoulderId, route.ShareToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not resolve the historic generation of boulder {BoulderId}", route.BoulderId);
            HistoricGeneration = route.Boulder != null && BoulderHoldGeneration is { } g
                && g < route.Boulder.Wall.CurrentGeneration
                    ? g
                    : null;
        }

        await LoadPhotoShasAsync();
    }

    /// <summary>
    /// Resolves <see cref="RenderHolds"/> for the view that is about to be drawn: the boulder's own
    /// holds in "Now", and the same holds TRANSLATED to the historic generation in "Then".
    /// <para>
    /// The translation is what makes a carried boulder visible at all. A hold carried through a wall
    /// update is a fresh row at today's generation pointing at today's panel; the historic view draws
    /// the OLD generation's panels, so the raw holds match none of them and every one is dropped.
    /// </para>
    /// <para>
    /// If the translation comes back empty (or fails) there is no hold set for that generation, so
    /// "Then" cannot be drawn at all and the method exits in "Now" with the boulder's own holds —
    /// which really are current-generation rows. A frozen boulder never takes that path: its holds
    /// already sit at the historic generation and translate to themselves.
    /// </para>
    /// <para>
    /// INVARIANT: <see cref="ShowHistoric"/>, <see cref="RenderHolds"/> and
    /// <see cref="HoldIds"/> describe ONE generation on every exit path. The half-updated
    /// pair is what made the overlay and the photo disagree, and it is structurally unreachable now:
    /// the single non-translated exit sets all three together.
    /// </para>
    /// </summary>
    public async Task ResolveRenderHoldsAsync()
    {
        UntranslatedHoldCount = 0;
        if (route.Boulder is null)
        {
            RenderHolds = [];
            HoldIds = [];
            return;
        }

        var own = route.Boulder.BoulderHolds
            .Select(bh => new BoulderHoldAtGeneration(bh.Hold, bh.Type, bh.Usage))
            .ToList();

        if (ShowHistoric && HistoricGeneration is { } gen)
        {
            List<BoulderHoldAtGeneration>? translated = null;
            try
            {
                var rows = await boulders.GetBoulderHoldsAtGenerationAsync(route.BoulderId, gen, route.ShareToken);
                translated = rows is { Count: > 0 } ? [.. rows] : null;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex, "Could not map boulder {BoulderId} onto generation {Generation}", route.BoulderId, gen);
            }

            if (translated is not null)
            {
                RenderHolds = translated;

                // Counted from the holds that came back with no match, never as a difference of set
                // sizes: two of the boulder's holds descending from ONE older row is a convergence,
                // and subtracting sizes reported it as a hold the view could not draw.
                UntranslatedHoldCount = BoulderGenerationView.UntranslatedHoldCount(
                    route.Boulder.BoulderHolds.Select(bh => bh.HoldId), translated);
                HoldIds = translated.Select(bh => bh.HoldId).ToHashSet();
                return;
            }

            // The translation produced nothing at all (empty, or it threw). There is no hold set for
            // that generation, so "Then" cannot be drawn honestly however sympathetically we word it
            // — and the boulder's own rows are CURRENT-generation rows. Falling through with them
            // while leaving ShowHistoric true is what put historic photos under current holds, with
            // every hold dropped and no note. The only truthful exit is "Now" with the current holds,
            // which the shared exit below takes.
        }

        // THE ONLY EXIT that is not a completed translation, and it forces "Now". ShowHistoric,
        // RenderHolds and HoldIds therefore describe ONE generation on every path out of
        // this method — the invariant the doc comment promises. The earlier half-updated pair
        // (historic mode, current holds) is now unrepresentable rather than merely unlikely.
        ShowHistoric = false;
        RenderHolds = own;
        HoldIds = own.Select(bh => bh.HoldId).ToHashSet();
    }

    /// <summary>
    /// Whether today's wall could actually DRAW this boulder: true when at least one of its own holds
    /// resolves onto a live panel (its home panel is live, or it carries no panel id and there is a
    /// live centre panel to put it on), false when none does, and null when the panels could not be
    /// read at all. This is the gate on every fallback out of "Then" — switching blindly to "Now" is
    /// what blanked the page for frozen boulders, whose every hold sits on a superseded panel.
    /// </summary>
    public async Task<bool?> RendersOnCurrentPanelsAsync()
    {
        if (route.Boulder is null)
        {
            return false;
        }

        try
        {
            var live = (await panels.GetPanelsAsync(route.WallId)).Where(p => p.IsLive).ToList();
            if (live.Count == 0)
            {
                // No panel viewer at all: the single-image arm draws the boulder's own holds over the
                // wall photo, which always renders.
                return true;
            }

            // BoulderGenerationView.RendersOnPanels, NOT RenderPanelId: the centre-panel fallback
            // must not count as "renders here" for a hold that is OLDER than the centre panel it
            // would land on. Evening Wood's holds are generation 0 with no panel id on a generation-3
            // wall; RenderPanelId happily drops them onto today's re-photographed centre panel, this
            // said "yes, Now works", and the page opened in "Now" painting generation-0 coordinates
            // over features that no longer exist. RenderPanelId keeps its own contract for the two
            // drawing call sites in LoadPanelData — narrowing it there would silently drop
            // never-stamped virtual holds from the current view, which is the hole it exists to
            // close.
            var placements = route.Boulder.BoulderHolds
                .Select(bh => new HoldPlacement(bh.Hold.WallPanelId, bh.Hold.Generation));
            return BoulderGenerationView.RendersOnPanels(live, placements);
        }
        catch (Exception ex)
        {
            logger.LogFailedRead(ex, "panels", route);

            // Unknown, and deliberately not "yes": staying put keeps whatever is on screen on screen.
            return null;
        }
    }

    /// <summary>
    /// Whether the page should OPEN in "Then". Only for a boulder that is genuinely frozen on an old
    /// generation — none of its holds live on a panel of today's wall, so "Now" would have nothing to
    /// draw. A carried boulder's holds ARE on today's panels, so it opens in "Now" and the toggle is
    /// there for whoever wants the old state. Decided from the panel ids on the holds, not from a
    /// flag: IsHistoric/NeedsReview say a review is due, not which image is the useful one.
    /// </summary>
    public async Task<bool> ShouldOpenHistoricAsync()
    {
        if (route.Boulder is null || !CanViewHistoric)
        {
            return false;
        }

        // Exactly the inverse of the gate every fallback uses, so the page can never open in a view
        // the fallback would immediately bounce it out of (or worse, bounce it into a blank one).
        // A hold with no panel id renders on whichever generation's centre panel is shown, so it is
        // present in "Now" too and must not push the page into the historic view; RenderPanelId is
        // what encodes that, and RendersOnCurrentPanelsAsync asks it directly.
        var renders = await RendersOnCurrentPanelsAsync();
        if (renders is null)
        {
            // The panels could not be read: fall back to the boulder's own hold generation, the rule
            // that predates the panel comparison.
            return BoulderHoldGeneration is { } g && g < route.Boulder.Wall.CurrentGeneration;
        }

        return !renders.Value;
    }

    /// <summary>
    /// The generation the boulder's own holds live at. FALLBACK ONLY now — the "Then" view uses
    /// <see cref="HistoricGeneration"/>, which also follows each hold's ancestor. This still beats
    /// Boulder.Generation (only stamped on create/revise) when the server cannot answer.
    /// </summary>
    private int? BoulderHoldGeneration => route.Boulder is { BoulderHolds.Count: > 0 }
        ? route.Boulder.BoulderHolds.Max(bh => bh.Hold.Generation)
        : null;
}
