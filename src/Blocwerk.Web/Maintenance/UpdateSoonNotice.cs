// <copyright file="UpdateSoonNotice.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Web.State;

namespace Blocwerk.Web.Maintenance;

/// <summary>
/// "An update is waiting for the busy gate": raised by the deploy (<c>POST /api/v1/maintenance/update-soon</c>) on
/// every poll that finds the app busy. Clients show "Blocwerk is updating soon, save your work"; at
/// <see cref="UpdateSoon.SaveAt"/> they save their open edits and open editors stop holding the deploy gate.
/// </summary>
/// <remarks>
/// In memory, expired on read, like <see cref="Core.Services.MaintenanceAnnouncer"/>: the notice describes this
/// process. The first raise of a stretch fixes <see cref="UpdateSoon.NoticedAt"/>; later raises only extend the
/// expiry, so the deploy's polling never pushes the save time back. A deploy that stops asking (cancelled, or the new
/// container is up) lets it drop after <see cref="Lifetime"/>.
/// </remarks>
public sealed class UpdateSoonNotice(TimeProvider timeProvider)
{
    /// <summary>How long after the notice open editors save by themselves.</summary>
    public static readonly TimeSpan SaveAfter = TimeSpan.FromMinutes(3);

    /// <summary>How long a notice lives after the deploy last raised it (the deploy polls once a minute).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly object gate = new();
    private UpdateSoon? current;

    /// <summary>Raised on the first raise of a stretch, on the caller's thread. Handlers must be quick and not throw.</summary>
    public event Action<UpdateSoon>? Raised;

    /// <summary>The live notice, or null.</summary>
    public UpdateSoon? Current
    {
        get
        {
            var now = timeProvider.GetUtcNow();
            lock (gate)
            {
                if (current is not null && current.ExpiresAt <= now)
                {
                    current = null;
                }

                return current;
            }
        }
    }

    /// <summary>True once the live notice's save time has come: open editors no longer hold the deploy gate.</summary>
    public bool SaveDue => Current is { } soon && timeProvider.GetUtcNow() >= soon.SaveAt;

    /// <summary>
    /// Whether <paramref name="entry"/> no longer holds the deploy gate because of this notice: only an editor (not
    /// background work) whose save reported its state kept for the live notice, with no input since, once its save time
    /// has come. A mark from an earlier notice never counts.
    /// </summary>
    public bool Released(EditActivityEntry entry)
    {
        var soon = Current;
        return soon is not null
            && timeProvider.GetUtcNow() >= soon.SaveAt
            && entry.SavedForNotice == soon.NoticedAt
            && !EditActivityPolicy.IsBackgroundWork(entry.EditKind);
    }

    /// <summary>Seconds until the live notice's save time (0 once due), or null when there is no notice.</summary>
    public int? SaveInSeconds() => Current?.SaveInSeconds(timeProvider.GetUtcNow());

    /// <summary>Raises the notice, or extends a live one without moving its save time.</summary>
    public UpdateSoon Raise()
    {
        var now = timeProvider.GetUtcNow();
        UpdateSoon soon;
        bool first;
        lock (gate)
        {
            first = current is null || current.ExpiresAt <= now;
            soon = first
                ? new UpdateSoon(now, now + SaveAfter, now + Lifetime)
                : current! with { ExpiresAt = now + Lifetime };
            current = soon;
        }

        if (first)
        {
            Publish(soon);
        }

        return soon;
    }

    private void Publish(UpdateSoon soon)
    {
        foreach (var handler in Raised?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action<UpdateSoon>)handler)(soon);
            }
            catch
            {
                // A circuit that went away must not stop the notice reaching the others.
            }
        }
    }
}
