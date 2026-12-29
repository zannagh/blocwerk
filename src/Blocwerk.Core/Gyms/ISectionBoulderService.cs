// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// The boulders of a gym's sections. Everybody signed in reads them; the gym's admins and moderators add and change them, and
/// where the gym lets climbers add, a climber changes their own and marks any as gone. Never from a kiosk tablet.
/// </summary>
public interface ISectionBoulderService
{
    /// <summary>The gym's open sections by name, for anybody who may read them; what its page shows.</summary>
    /// <param name="gymId">The gym whose sections are read.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The sections, none when the reader may not read them, on a tablet, or when the gym has none.</returns>
    Task<IReadOnlyList<GymSectionCard>> SectionsAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Every boulder that stands in the gym's open sections, for its map: the latest set first.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulders, none for the same readers as <see cref="SectionsAsync"/>.</returns>
    Task<IReadOnlyList<GymMapBoulder>> OnMapAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>What hung in the gym's open sections on a day, with the reader's own result of that day.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="day">The day on the reader's calendar.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The sections with a boulder that day, none for the same readers as <see cref="SectionsAsync"/>.</returns>
    Task<GymDay> OnDayAsync(Guid gymId, DateOnly day, CancellationToken ct = default);

    /// <summary>What hung in the gym of one of the reader's own sessions on its day, as <see cref="OnDayAsync"/> reads it.</summary>
    /// <param name="sessionId">The session, a past one open for logging as a rule.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The day, or null when the session is not the reader's or was in no gym.</returns>
    Task<GymDay?> OnSessionDayAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>A section and its boulders.</summary>
    /// <param name="sectionId">The section.</param>
    /// <param name="archived">The archived boulders instead of those that stand there now.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The section, or null when the reader may not read it or it is none.</returns>
    Task<SectionBoulderList?> ListAsync(Guid sectionId, bool archived = false, CancellationToken ct = default);

    /// <summary>One boulder.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulder, or null when the reader may not read it or it is in no section.</returns>
    Task<SectionBoulderDetail?> GetAsync(Guid boulderId, CancellationToken ct = default);

    /// <summary>Boulders there now of the same colour and at most one grade away or of the same level, to look at before adding the same one twice.</summary>
    /// <param name="sectionId">The section.</param>
    /// <param name="grade">The grade entered.</param>
    /// <param name="holdColor">The colour entered.</param>
    /// <param name="levelId">The level entered, in a gym with grades of its own.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulders, none for a grade or section that is not known.</returns>
    Task<IReadOnlyList<SectionBoulderView>> SimilarAsync(
        Guid sectionId, string grade, string holdColor, Guid? levelId = null, CancellationToken ct = default);

    /// <summary>Adds a boulder.</summary>
    /// <param name="sectionId">The section.</param>
    /// <param name="input">What was entered.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulder.</returns>
    Task<SectionBoulderView> AddAsync(Guid sectionId, SectionBoulderInput input, CancellationToken ct = default);

    /// <summary>Changes a boulder. Another grade is for the people who run the gym, and settles the votes on it.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="input">What it is from now on.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The boulder.</returns>
    Task<SectionBoulderView> EditAsync(Guid boulderId, SectionBoulderInput input, CancellationToken ct = default);

    /// <summary>Archives a boulder that stands there no more: the people who run the gym, and every climber where the gym lets climbers
    /// add, up to a number a day. Logs, votes, comments and clips stay, and everybody still reads it. The gym's log records who.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task ArchiveAsync(Guid boulderId, CancellationToken ct = default);

    /// <summary>
    /// Brings a boulder back from the archive: the people who run the gym. One that was taken down, never whoever added it; and
    /// one an app admin took down only an app admin, who needs no role in the gym.
    /// </summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it stands there again.</returns>
    Task BringBackAsync(Guid boulderId, CancellationToken ct = default);

    /// <summary>
    /// Brings back what is gone in the gym because the person who marked this boulder as gone said so, from 7 days before it on.
    /// For the people who run the gym, about somebody who doesn't. Nothing that was taken down, went with a reset, or is in a closed section.
    /// </summary>
    /// <param name="boulderId">One of the boulders.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many came back, and how many did not fit.</returns>
    Task<SectionBringBack> BringBackAllAsync(Guid boulderId, CancellationToken ct = default);

    /// <summary>The section was set anew: archives every boulder there. For the people who run the gym; the gym's log records it.</summary>
    /// <param name="sectionId">The section.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many were archived.</returns>
    Task<int> ResetAsync(Guid sectionId, CancellationToken ct = default);

    /// <summary>
    /// Brings back what went with a reset of the last 7 days, for a reset that was a mistake. For the people who run the gym; the
    /// gym's log records it. What was added since stays, and what was taken down stays gone.
    /// </summary>
    /// <param name="sectionId">The section, an open one.</param>
    /// <param name="at">When the reset was (<see cref="SectionLastReset.At"/>).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many came back, and how many did not fit.</returns>
    Task<SectionBringBack> UndoResetAsync(Guid sectionId, DateTimeOffset at, CancellationToken ct = default);
}
