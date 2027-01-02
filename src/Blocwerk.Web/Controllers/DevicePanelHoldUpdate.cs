// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// A hold the editor changed. Without <see cref="KeepAbsent"/> it is the hold's whole new state, as the web editor sends
/// it (<see cref="HoldEdit.FromEditorState"/>): colour, category, kickboard, material and hand type are written as sent
/// (left out or null clears), the position always, and the outline, name and base are kept when left out. With
/// <see cref="KeepAbsent"/> only the fields sent are written: left out keeps, an explicit null clears. Pull, squeeze and
/// productId are read that way in both readings, also without <see cref="KeepAbsent"/>: older builds send the whole state
/// without them.
/// </summary>
public sealed class DevicePanelHoldUpdate
{
    private readonly HashSet<string> sent = [];
    private double x;
    private double y;
    private double radius;
    private string? color;
    private HoldCategory category;
    private bool isOnKickboard;
    private List<ShapePoint>? shapePoints;
    private string? name;
    private HoldMaterial? material;
    private HoldHandType? handType;
    private Guid? stackedOnHoldId;
    private ShapePoint? pull;
    private ShapePoint? squeeze;
    private Guid? productId;
    private Guid? setMemberId;
    private IReadOnlyList<string>? mount;
    private double? turn;
    private HoldForHand? forHand;
    private bool? useWallArrow;

    /// <summary>The hold.</summary>
    public Guid Id { get; set; }

    /// <summary>
    /// True to write only the fields sent: one left out is kept, an explicit null clears it. X, y and radius then go
    /// together (all or none). False (and left out, as older builds send it) is the whole-state reading above.
    /// </summary>
    public bool KeepAbsent { get; set; }

    /// <summary>
    /// The hold's <c>revision</c> as the app read it, or null to write whatever the hold is now. A hold that changed since
    /// is not written when this update would change it: the batch answers 409, after saving the rest, with its id in
    /// <c>saved.stale</c> and its current state in <c>current</c>.
    /// </summary>
    public int? ExpectedRevision { get; set; }

    /// <summary>Centre across the panel photo, 0..1.</summary>
    public double X { get => x; set => Mark(nameof(X), out x, value); }

    /// <summary>Centre down the panel photo, 0..1.</summary>
    public double Y { get => y; set => Mark(nameof(Y), out y, value); }

    /// <summary>Radius in photo widths.</summary>
    public double Radius { get => radius; set => Mark(nameof(Radius), out radius, value); }

    /// <summary>The colour; null clears it.</summary>
    public string? Color { get => color; set => Mark(nameof(Color), out color, value); }

    /// <summary>True when the colour is only sent back unchanged and is still the detection's proposal.</summary>
    public bool ColorStillProposed { get; set; }

    /// <summary>Hand or Foot.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldCategory>))]
    public HoldCategory Category { get => category; set => Mark(nameof(Category), out category, value); }

    /// <summary>True for a hold on the kickboard.</summary>
    public bool IsOnKickboard { get => isOnKickboard; set => Mark(nameof(IsOnKickboard), out isOnKickboard, value); }

    /// <summary>The outline (offsets from the centre); left out, it is kept (see <see cref="ResetToCircle"/>).</summary>
    public List<ShapePoint>? ShapePoints { get => shapePoints; set => Mark(nameof(ShapePoints), out shapePoints, value); }

    /// <summary>For a smooth outline, the points the user placed.</summary>
    public List<ShapePoint>? ShapeControlPoints { get; set; }

    /// <summary>True to drop the outline and make the hold a circle again.</summary>
    public bool ResetToCircle { get; set; }

    /// <summary>The name; left out, it is kept.</summary>
    public string? Name { get => name; set => Mark(nameof(Name), out name, value); }

    /// <summary>The material; null clears it.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldMaterial>))]
    public HoldMaterial? Material { get => material; set => Mark(nameof(Material), out material, value); }

    /// <summary>The hand type; null clears it.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldHandType>))]
    public HoldHandType? HandType { get => handType; set => Mark(nameof(HandType), out handType, value); }

    /// <summary>
    /// The pull direction, as an offset from the centre. Left out, it is kept, also without <see cref="KeepAbsent"/>; an
    /// explicit null clears it. With one that has no direction the hold is left out (<c>saved.refused</c>).
    /// </summary>
    public ShapePoint? Pull { get => pull; set => Mark(nameof(Pull), out pull, value); }

    /// <summary>
    /// True when <see cref="Pull"/> is the hold's <c>proposedPull</c>, kept as it is. It is then written only while the hold still
    /// has a suggestion; when somebody set or removed the direction meanwhile, the hold keeps what it has, and that is no error.
    /// </summary>
    public bool PullWasSuggested { get; set; }

    /// <summary>
    /// True to remove the hold's <c>proposedPull</c> without setting a direction. A null <see cref="Pull"/> does not do that.
    /// </summary>
    public bool DropProposedPull { get; set; }

    /// <summary>The squeeze axis, by the same rules as <see cref="Pull"/>.</summary>
    public ShapePoint? Squeeze { get => squeeze; set => Mark(nameof(Squeeze), out squeeze, value); }

    /// <summary>
    /// The shared hold product. Left out, it is kept, also without <see cref="KeepAbsent"/>; an explicit null clears it. A
    /// merged product's id is taken as the product it became; an id of no product stops the batch with 400.
    /// </summary>
    public Guid? ProductId { get => productId; set => Mark(nameof(ProductId), out productId, value); }

    /// <summary>Which hold of the set; left out, it is kept, also without <see cref="KeepAbsent"/>. An explicit null clears it.</summary>
    public Guid? SetMemberId { get => setMemberId; set => Mark(nameof(SetMemberId), out setMemberId, value); }

    /// <summary>How it is mounted, "Screw" and "Bolt"; left out, it is kept, also without <see cref="KeepAbsent"/>.</summary>
    public IReadOnlyList<string>? Mount { get => mount; set => Mark(nameof(Mount), out mount, value); }

    /// <summary>
    /// How the 3D shape is turned on the photo, degrees counterclockwise. Left out, it is kept, also without
    /// <see cref="KeepAbsent"/>, unless the update chooses another product or set hold; an explicit null forgets it.
    /// </summary>
    public double? Turn { get => turn; set => Mark(nameof(Turn), out turn, value); }

    /// <summary>Which hand the hold is for. Left out, it is kept, also without <see cref="KeepAbsent"/>; null is "not said".</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<HoldForHand>))]
    public HoldForHand? ForHand { get => forHand; set => Mark(nameof(ForHand), out forHand, value); }

    /// <summary>Whether the arrow drawn on the wall counts. Left out, it is kept, also without <see cref="KeepAbsent"/>.</summary>
    public bool? UseWallArrow { get => useWallArrow; set => Mark(nameof(UseWallArrow), out useWallArrow, value); }

    /// <summary>The hold this one is screwed onto (a saved id, or an added hold's clientId); left out, it is kept.</summary>
    public Guid? StackedOnHoldId { get => stackedOnHoldId; set => Mark(nameof(StackedOnHoldId), out stackedOnHoldId, value); }

    /// <summary>True to take the hold off the one it is stacked on.</summary>
    public bool Unstack { get; set; }

    /// <summary>True when <see cref="KeepAbsent"/> is on and only some of x, y and radius were sent.</summary>
    public bool SplitsGeometry() =>
        KeepAbsent && new[] { nameof(X), nameof(Y), nameof(Radius) }.Count(sent.Contains) is 1 or 2;

    /// <summary>The service's edit for this update; <paramref name="saved"/> maps added holds' client ids to their saved ids.</summary>
    public HoldEdit ToEdit(IReadOnlyDictionary<Guid, Guid> saved) =>
        (KeepAbsent ? SentFields() : WholeState()) with
        {
            StackedOn = Base(saved),
            ExpectedRevision = ExpectedRevision,
            PullWasSuggested = PullWasSuggested,
            DropProposedPull = DropProposedPull,
            Turn = Field(nameof(Turn), Turn),
            ForHand = Field(nameof(ForHand), ForHand ?? HoldForHand.NotSaid),
            UseWallArrow = Field(nameof(UseWallArrow), UseWallArrow ?? false),
            SetMember = Field(nameof(SetMemberId), SetMemberId),
            Mount = sent.Contains(nameof(Mount)) ? FieldUpdate<HoldMounts?>.Set(HoldMountNames.Parse(Mount)) : FieldUpdate<HoldMounts?>.Keep,
        };

    private HoldEdit WholeState() =>
        HoldEdit.FromEditorState(
            X, Y, Radius, Color, Category, IsOnKickboard, ShapePoints, Name, Material, HandType,
            flagBouldersOnMove: false,
            colorStillProposed: ColorStillProposed,
            resetToCircle: ResetToCircle,
            shapeControlPoints: ShapeControlPoints,
            pull: Field(nameof(Pull), Pull),
            product: Field(nameof(ProductId), ProductId),
            squeeze: Field(nameof(Squeeze), Squeeze));

    private HoldEdit SentFields() => new()
    {
        X = X,
        Y = Y,
        Radius = Radius,
        KeepGeometry = !sent.Contains(nameof(X)),
        Color = Field(nameof(Color), Color),
        ColorStillProposed = ColorStillProposed,
        Category = Field(nameof(Category), Category),
        IsOnKickboard = Field(nameof(IsOnKickboard), IsOnKickboard),
        ShapePoints = ResetToCircle ? FieldUpdate<List<ShapePoint>?>.Set(null) : Field(nameof(ShapePoints), ShapePoints),
        ShapeControlPoints = ShapePoints is null ? null : ShapeControlPoints,
        Name = Field(nameof(Name), Name),
        Material = Field(nameof(Material), Material),
        HandType = Field(nameof(HandType), HandType),
        Pull = Field(nameof(Pull), Pull),
        Product = Field(nameof(ProductId), ProductId),
        Squeeze = Field(nameof(Squeeze), Squeeze),
        FlagBouldersOnMove = false,
    };

    /// <summary>
    /// Unstack, or a sent base (mapped from an added hold's clientId); otherwise kept. With <see cref="KeepAbsent"/> an
    /// explicit null base also unstacks.
    /// </summary>
    private FieldUpdate<Guid?> Base(IReadOnlyDictionary<Guid, Guid> saved) =>
        Unstack ? FieldUpdate<Guid?>.Set(null)
        : StackedOnHoldId is { } on ? FieldUpdate<Guid?>.Set(saved.TryGetValue(on, out var id) ? id : on)
        : KeepAbsent ? Field(nameof(StackedOnHoldId), (Guid?)null)
        : FieldUpdate<Guid?>.Keep;

    private FieldUpdate<T> Field<T>(string field, T value) =>
        sent.Contains(field) ? FieldUpdate<T>.Set(value) : FieldUpdate<T>.Keep;

    private void Mark<T>(string field, out T target, T value)
    {
        sent.Add(field);
        target = value;
    }
}
