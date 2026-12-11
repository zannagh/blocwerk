// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.Channels;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// The in-process queue of pending APNs sends, as <see cref="PushSendQueue"/> is for web push: filled by
/// <see cref="PushNotificationService"/> after the triggering change is saved, drained by
/// <see cref="ApnsSenderBackgroundService"/>. Bounded; when full the oldest send is dropped instead of blocking the
/// request. Best-effort by design: a restart loses what is still queued.
/// </summary>
public sealed class ApnsSendQueue
{
    private readonly Channel<ApnsSendJob> channel = Channel.CreateBounded<ApnsSendJob>(
        new BoundedChannelOptions(2048)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

    /// <summary>Enqueues a send. False only once the channel is completed.</summary>
    public bool TryEnqueue(ApnsSendJob job) => channel.Writer.TryWrite(job);

    /// <summary>Drains queued sends until the token is cancelled.</summary>
    public IAsyncEnumerable<ApnsSendJob> ReadAllAsync(CancellationToken cancellationToken) =>
        channel.Reader.ReadAllAsync(cancellationToken);
}
