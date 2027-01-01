// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>One thing that waits for the signed-in person. Nothing is stored for it: it is worked out from what waits.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Id">The request, report, product, gym or boulder; empty for the training photos.</param>
/// <param name="Title">The headline.</param>
/// <param name="At">Since when it waits.</param>
/// <param name="Link">The website page that shows it in full.</param>
public sealed record AttentionEntry(AttentionKind Kind, Guid Id, string Title, DateTimeOffset At, string Link)
{
    /// <summary>Gets what somebody wrote, to be shown as a quotation.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the line of facts under it.</summary>
    public string? Detail { get; init; }

    /// <summary>Gets the address of somebody asking to join, who was told it would be shown.</summary>
    public string? Email { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Email"/> is confirmed.</summary>
    public bool EmailConfirmed { get; init; }

    /// <summary>Gets the words on the link.</summary>
    public string? LinkText { get; init; }

    /// <summary>Gets the answers this person may give here; empty where the page of the entry is needed.</summary>
    public IReadOnlyList<AttentionAnswer> Answers { get; init; } = [];

    /// <summary>Gets the wall it is about.</summary>
    public Guid? WallId { get; init; }

    /// <summary>Gets the gym it is about.</summary>
    public Guid? GymId { get; init; }

    /// <summary>Gets the grade question of a disputed grade.</summary>
    public AttentionGradeQuestion? Grade { get; init; }

    /// <summary>Gets the website of a suggested gym: http or https, as the suggestion checked it.</summary>
    public string? Website { get; init; }

    /// <summary>Gets the name a suggested gym is approved with.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the address a suggested gym is approved with.</summary>
    public string? Address { get; init; }
}
