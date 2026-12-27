// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <content>The steps after the time: where it was, and opening it there (or adding it with grades only).</content>
public partial class PastSessionPage
{
    // From the gym page the gym is known: it opens there at once. Otherwise the question where comes first.
    private async Task NextAsync()
    {
        error = null;
        if (await StartAsync() is null)
        {
            return;
        }

        if (gym is not null)
        {
            await OpenInGymAsync(gym);
            return;
        }

        step = PastStep.Where;
    }

    // One home wall: no need to pick it.
    private async Task PickHomeAsync()
    {
        walls = (await Walls.GetMyWallsAsync()).Where(w => w.GymId is null && w.Kind == WallKind.Board).ToList();
        if (walls.Count == 1)
        {
            await OpenOnWallAsync(walls[0]);
            return;
        }

        step = PastStep.PickWall;
    }

    private Task OpenInGymAsync(GymView picked) =>
        OpenAsync(picked.Id, null, Grade is null ? $"/gyms/{picked.Id}" : $"/session/logging?grade={Uri.EscapeDataString(Grade)}");

    private Task OpenOnWallAsync(Wall picked) => OpenAsync(null, picked.Id, $"/walls/{picked.Id}?view=boulders");

    private async Task OpenAsync(Guid? gymId, Guid? wallId, string then)
    {
        if (adding || await StartAsync() is not { } from)
        {
            return;
        }

        adding = true;
        error = null;
        try
        {
            await SessionState.OpenPastAsync(gymId, wallId, from, minutes, KeyOfThisTry());
            Navigation.NavigateTo(then);
        }
        catch (Exception ex)
        {
            error = Refusal(ex, "The session was not opened. Please try again.");
        }
        finally
        {
            adding = false;
        }
    }

    // "Grades only": the way it always was, added at once, then the grades.
    private async Task AddAsync()
    {
        if (adding || session is not null || await StartAsync() is not { } from)
        {
            return;
        }

        adding = true;
        error = null;
        try
        {
            session = await Sessions.AddPastSessionAsync(gym?.Id, from, minutes, KeyOfThisTry());
        }
        catch (Exception ex)
        {
            error = Refusal(ex, "The session was not added. Please try again.");
        }
        finally
        {
            adding = false;
        }
    }

    // The browser knows its own zone, also what it was on that day; the server never guesses it. Null when none is picked.
    private async Task<DateTimeOffset?> StartAsync()
    {
        var instant = await Js.InvokeAsync<string?>("bwTime.toInstant", start);
        if (!DateTimeOffset.TryParse(instant, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var from)
            || !DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            error = "Please pick the day and time you started.";
            return null;
        }

        // With the browser's offset: the day of the boulders is the day on the climber's own clock.
        var offset = TimeSpan.FromMinutes(Math.Round((clock - from.UtcDateTime).TotalMinutes));
        return new DateTimeOffset(clock, offset);
    }

    private static string Refusal(Exception ex, string otherwise) => ex switch
    {
        UserFacingException refused => PastRefusal.Words(refused.Message),
        TermsNotAcceptedException terms => terms.Message,
        InvalidOperationException { Message: GymClimberAccess.NotNow or GymService.NotFoundMessage or SessionService.PastWallMessage } known => known.Message,
        _ => otherwise,
    };
}
