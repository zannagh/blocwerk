// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Shows the new home wall form while another one may be added, else the way to ask for one more.</summary>
public partial class HomeWallGate
{
    private bool busy;

    /// <summary>Gets or sets the new-wall form.</summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Gets or sets a value indicating whether the limit applies: a gym's wall does not count.</summary>
    [Parameter]
    public bool Applies { get; set; }

    /// <summary>Gets the caller's allowance; null until read, and where it does not apply.</summary>
    internal WallAllowance? Mine { get; private set; }

    /// <summary>Gets or sets the reason as typed.</summary>
    internal string Reason { get; set; } = string.Empty;

    /// <summary>Gets the last refusal, in the service's words.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IWallAllowanceService Allowances { get; set; } = null!;

    /// <summary>Sends the request and reads where it stands.</summary>
    internal async Task AskAsync()
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            await Allowances.AskAsync(Reason);
            await ReadAsync();
        }
        catch (Exception ex) when (ex is UserFacingException or TermsNotAcceptedException or KioskRestrictedException)
        {
            Error = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            Error = "This account can't ask for walls.";
        }
        finally
        {
            busy = false;
        }
    }

    // Read once: a wall just created must not swap the form away while the page is left.
    protected override Task OnInitializedAsync() => Applies ? ReadAsync() : Task.CompletedTask;

    private async Task ReadAsync()
    {
        try
        {
            Mine = await Allowances.MineAsync();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            // The form stays and says the refusal when it is sent.
            Mine = null;
        }
    }
}
