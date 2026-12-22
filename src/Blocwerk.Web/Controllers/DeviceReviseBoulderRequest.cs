// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// The companion app's revise body (<c>PUT /api/v1/walls/{w}/boulders/{b}</c>). Unlike the offline queue's full form
/// snapshot (<see cref="ReviseBoulderRequest"/>), every field is optional and a field left out (or null) keeps the
/// boulder's current value, so a partial save never erases setters, rule flags, the foot colour or a draft's holds.
/// Clearing is explicit: <c>""</c> clears the grade, foot colour or custom rule, <c>[]</c> clears the setters or hold types.
/// </summary>
public sealed class DeviceReviseBoulderRequest
{
    /// <summary>The replay key; required on the companion app's setter routes.</summary>
    public Guid? ClientRequestId { get; set; }

    public string? Name { get; set; }

    /// <summary>A Font or V grade; "" clears it.</summary>
    public string? Grade { get; set; }

    /// <summary>
    /// A circuit's grades for two and more laps, in that order; the boulder's grade is the one for one lap.
    /// Left out keeps them, an empty list makes the boulder no circuit.
    /// </summary>
    public List<string?>? LapGrades { get; set; }

    public bool? KickboardFootholdsOn { get; set; }

    public bool? HandsFollowFeet { get; set; }

    /// <summary>The only colour feet may use; "" clears it.</summary>
    public string? FootColorOnly { get; set; }

    public bool? NoMatch { get; set; }

    /// <summary>The custom rule; "" clears it.</summary>
    public string? CustomRule { get; set; }

    /// <summary>The style tags as <c>BoulderStyle</c> flags; 0 clears them.</summary>
    public int? Styles { get; set; }

    /// <summary>
    /// Every style flag the sender can show and switch off. A stored style outside it is kept whatever <see cref="Styles"/>
    /// says; left out, it means the first nine (flags 1 to 256).
    /// </summary>
    public int? KnownStyles { get; set; }

    /// <summary>
    /// The hold types: a built-in one by name, a wall's own one (the boulders document's <c>wallHoldTypes</c>) by its bit,
    /// <c>custom-16</c> for flag 65536, which still names it after a rename. An unknown value is ignored. An empty list
    /// clears them.
    /// </summary>
    public List<string?>? HoldTypes { get; set; }

    /// <summary>
    /// Every hold-type flag the sender can show and switch off. A stored type outside it is kept whatever
    /// <c>holdTypes</c> says; left out, it means the seven built-in types (flags 1 to 64).
    /// </summary>
    public int? KnownHoldTypes { get; set; }

    /// <summary>The boulder's holds, replacing the stored ones; never empty.</summary>
    public List<BoulderHoldDto>? Holds { get; set; }

    /// <summary>The setters as wall-member user ids, replacing the stored ones; an empty list clears them.</summary>
    public List<Guid>? Setters { get; set; }
}
