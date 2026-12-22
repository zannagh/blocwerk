// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What <see cref="GuestTextCleaner"/> leaves of a comment: nobody's name who is not shown by it.</summary>
public sealed class GuestTextCleanerTests
{
    private static readonly GuestPerson Anna = Person("Anna Berg", GuestShowing.MadeUp, "anna.climbs");
    private static readonly GuestPerson Juergen = Person("J\u00fcrgen Gro\u00df", GuestShowing.MadeUp, "jg92");
    private static readonly GuestPerson Max = Person("Max", GuestShowing.MadeUp);
    private static readonly GuestPerson Gone = Person("Tobias Falk", GuestShowing.LeftOut);
    private static readonly GuestPerson Clara = Person("Clara Stein", GuestShowing.AsThemselves);

    [Theory]
    [InlineData("nice one Anna", "nice one someone")]
    [InlineData("nice one ANNA!", "nice one someone!")]
    [InlineData("Annas beta is better", "someone beta is better")]
    [InlineData("Anna's beta", "someone's beta")]
    [InlineData("ask Anna B. about it", "ask someone. about it")]
    [InlineData("J\u00fcrgen, JUERGEN, Jurgen and Ju\u0308rgen", "someone, someone, someone and someone")]
    [InlineData("Herr Gro\u00df oder Gross", "Herr someone oder someone")]
    [InlineData("An\u200bna was here", "someone was here")]
    [InlineData("annaberg was here", "someone was here")]
    [InlineData("anna92 was here", "someone was here")]
    [InlineData("Max effort", "someone effort")]
    [InlineData("Tobias Falk left", "someone left")]
    [InlineData("maximal hard, bananas", "maximal hard, bananas")]
    [InlineData("Clara Stein showed me", "Clara Stein showed me")]
    [InlineData("she climbs well", "she climbs well")]
    [InlineData("thanks Anna Berg", "thanks someone")]
    [InlineData("thanks anna  BERG", "thanks someone")]
    [InlineData("Anna Bergs beta", "someone beta")]
    [InlineData("thanks Anna\U0001F44D", "thanks someone\U0001F44D")]
    [InlineData("thanks Ma-x", "thanks someone")]
    [InlineData("Anna Berg 5 times", "someone 5 times")]
    [InlineData("Max's beta", "someone's beta")]
    public void APartOfAName_IsSomeone(string text, string expected) => Assert.Equal(expected, Clean(text, sharer: true));

    [Theory]
    [InlineData("thanks @anna.climbs.", "thanks {0}.")]
    [InlineData("thanks @AnnaBerg!", "thanks {0}!")]
    public void AHandleBehindAnAt_IsTheVisitsNameOfThatPerson(string text, string expected)
    {
        var (cast, names) = Cast();

        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture, expected, names[Anna.Id]), cast.Clean(text, new GuestIdentity("X", false)));
    }

    /// <summary>A made-up name in the place of an ordinary word would tell the reader what the real name is.</summary>
    [Fact]
    public void AOneWordName_BecomesTheMadeUpNameOnlyAsAHandle()
    {
        var (cast, names) = Cast();

        Assert.Equal($"{GuestTextCleaner.Someone} effort by {names[Max.Id]}", cast.Clean("Max effort by @max", new GuestIdentity("X", false)));
    }

    [Theory]
    [InlineData("see https://example.org/a?b=c now", "see [removed] now")]
    [InlineData("see instagram.com/some.body now", "see [removed] now")]
    [InlineData("www.example.org", "[removed]")]
    [InlineData("write me: a.b+c@mail.example.org", "write me: [removed]")]
    [InlineData("call +49 (0)170 123 45 67", "call [removed]")]
    [InlineData("follow @some.body.else", "follow someone")]
    [InlineData("since 12.12.2026 it is 7a. Then 6b+", "since 12.12.2026 it is 7a. Then 6b+")]
    public void ContactsOfWhoeverDoesNotShare_AreTakenOut(string text, string expected) => Assert.Equal(expected, Clean(text, sharer: false));

    [Fact]
    public void ASharersLink_Stays_UnlessItNamesSomebodyElse() =>
        Assert.Equal("https://example.org/topo and [removed]", Clean("https://example.org/topo and instagram.com/anna.climbs", sharer: true));

    /// <summary>Whose address or number it is cannot be told, also when the author shares their own info.</summary>
    [Theory]
    [InlineData("Annas number is 0170 123 45 67", "someone number is [removed]")]
    [InlineData("write a.b@example.org", "write [removed]")]
    [InlineData("https://wa.example/491701234567", "[removed]")]
    [InlineData("https://example.org/?to=a.b@example.org", "[removed]")]
    public void MailAddressesAndPhoneNumbers_GoFromASharersCommentToo(string text, string expected) => Assert.Equal(expected, Clean(text, sharer: true));

    /// <summary>Everybody can tell which words stood there, so a made-up name in their place would tell whose it is.</summary>
    [Theory]
    [InlineData("send it!", "someone!")]
    [InlineData("on top rope", "on someone")]
    [InlineData("Top Rope is fun", "someone is fun")]
    [InlineData("no hands", "someone")]
    [InlineData("Anna-Lena and anna lena", "someone and someone")]
    public void ANameMadeOfOrdinaryWords_NeverBecomesTheMadeUpName(string text, string expected)
    {
        var people = new[] { Person("Finn", GuestShowing.MadeUp, "send.it"), Person("Top Rope", GuestShowing.MadeUp), Person("no.hands", GuestShowing.MadeUp), Person("Annalena", GuestShowing.MadeUp) };

        Assert.Equal(expected, new GuestVisit().Meet(people).Clean(text, new GuestIdentity("X", false)));
    }

    [Fact]
    public void OfSomebodyWhoShares_OnlyTheNameTheyAreShownByStays()
    {
        var crimpy = Person("Crimpy Stein", GuestShowing.AsThemselves, "Clara Stein", "crimpy.stein");

        var clean = new GuestVisit().Meet([crimpy]).Clean("Crimpy Stein, Crimpy, @crimpy.stein, Clara Stein and Clara", new GuestIdentity("X", false));

        Assert.Equal("Crimpy Stein, Crimpy, @crimpy.stein, someone and someone", clean);
    }

    [Fact]
    public void AnEmojiMadeOfSeveral_StaysOne() =>
        Assert.Equal("\U0001F469\u200D\U0001F680 yes", Clean("\U0001F469\u200D\U0001F680 y\u200Des", sharer: true));

    [Fact]
    public void ANameTwoPeopleHave_IsNobodys_AlsoWhenOneOfThemShares()
    {
        var people = new[] { Person("Clara Stein", GuestShowing.AsThemselves), Person("Clara Huber", GuestShowing.MadeUp) };

        var clean = new GuestVisit().Meet(people).Clean("Clara and Clara Stein", new GuestIdentity("X", false));

        Assert.Equal("someone and Clara Stein", clean);
    }

    /// <summary>Names are chosen by people: one that is a pattern is only text here, and a long comment stays quick.</summary>
    [Fact]
    public void ANameThatIsAPattern_AndALongComment_DoNoHarm()
    {
        var cast = new GuestVisit().Meet([Person("(a+)+$ .*", GuestShowing.MadeUp), Anna]);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var clean = cast.Clean(new string('a', 5000) + "! " + string.Concat(Enumerable.Repeat("a.", 2000)) + " Anna", new GuestIdentity("X", true));

        Assert.EndsWith(GuestTextCleaner.Someone, clean, StringComparison.Ordinal);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed}");
    }

    private static string Clean(string text, bool sharer) => Cast().Cast.Clean(text, new GuestIdentity("X", MadeUp: !sharer));

    private static (GuestCast Cast, Dictionary<Guid, string> Names) Cast()
    {
        var people = new[] { Anna, Juergen, Max, Gone, Clara };
        var cast = new GuestVisit().Meet(people);
        return (cast, people.Where(p => cast.Of(p.Id) is not null).ToDictionary(p => p.Id, p => cast.Of(p.Id)!.Name));
    }

    private static GuestPerson Person(string name, GuestShowing showing, params string[] aliases) => new(Guid.NewGuid(), name, aliases, showing);
}
