// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.HoldTools;

/// <summary>
/// Which hold the product picker is open for. Selecting another hold closes what was open for the last one (the typed
/// names, the details, an error), so nothing typed for hold A is applied to hold B.
/// </summary>
public sealed class HoldProductPickerSession
{
    private Guid? holdId;
    private Guid? productId;
    private bool loaded;

    /// <summary>True while the manufacturer and product fields are open.</summary>
    public bool Editing { get; set; }

    /// <summary>True while the product details are open.</summary>
    public bool DetailsOpen { get; set; }

    /// <summary>The last refusal, shown until the next action.</summary>
    public string? Error { get; set; }

    /// <summary>
    /// Counts the holds selected so far. An async step captures it before it awaits and drops its result when it moved
    /// (<see cref="IsCurrent"/>): an answer that arrives after another hold was selected belongs to no shown hold.
    /// </summary>
    public int Generation { get; private set; }

    /// <summary>Whether <paramref name="generation"/>, captured before an await, is still the selected hold's.</summary>
    /// <param name="generation">The captured <see cref="Generation"/>.</param>
    /// <returns>True when the hold did not change meanwhile.</returns>
    public bool IsCurrent(int generation) => generation == Generation;

    /// <summary>Follows the editor's selection; true when the product must be read again.</summary>
    /// <param name="hold">The selected hold.</param>
    /// <param name="product">Its product.</param>
    /// <returns>Whether the shown product changed.</returns>
    public bool Follow(Guid hold, Guid? product)
    {
        if (hold != holdId)
        {
            (Editing, DetailsOpen, Error) = (false, false, null);
            Generation++;
        }

        var reload = !loaded || hold != holdId || product != productId;
        (holdId, productId, loaded) = (hold, product, true);
        return reload;
    }

    /// <summary>Notes the product the picker just set, so the next parameters do not read it again.</summary>
    /// <param name="product">The product.</param>
    public void Chose(Guid? product)
    {
        productId = product;
        Editing = false;
    }
}
