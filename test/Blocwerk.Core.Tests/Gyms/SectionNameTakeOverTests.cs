// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Taking over a page's names joins them with what the reader's session knows already.</summary>
public sealed class SectionNameTakeOverTests
{
    private readonly Guid reader = Guid.NewGuid();
    private readonly Guid boulder = Guid.NewGuid();
    private readonly Guid anna = Guid.NewGuid();
    private readonly SectionNameHandoff handoff = new();

    // Seen by name, then she stops sharing, then the reader comes back over a page the server drew, which knew nothing.
    [Fact]
    public void WhoWasSeenByName_IsStillLeftOut_AfterTakingOver()
    {
        var session = new SectionNames(handoff: handoff);
        Show(session, GuestShowing.AsThemselves);
        var server = new SectionNames(handoff: handoff);
        Assert.NotNull(Show(server, GuestShowing.MadeUp));

        Assert.True(session.TakeOver(server.HandOff(reader, boulder)!, reader, boulder));

        Assert.Null(Show(session, GuestShowing.MadeUp));
    }

    [Fact]
    public void AMadeUpName_IsTheOneThePageShowed()
    {
        var session = new SectionNames(handoff: handoff);
        Show(session, GuestShowing.MadeUp);
        var server = new SectionNames(handoff: handoff);
        var drawn = Show(server, GuestShowing.MadeUp);

        session.TakeOver(server.HandOff(reader, boulder)!, reader, boulder);

        Assert.Equal(drawn, Show(session, GuestShowing.MadeUp));
    }

    private string? Show(SectionNames names, GuestShowing showing) =>
        names.VisitOf(boulder).Meet([new GuestPerson(anna, "Anna Example", [], showing)], GuestNamePart.Whole)
            .Of(anna)?.Name;
}
