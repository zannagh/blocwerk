// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Blocwerk.Core.Tests.Scan.Bench;

/// <summary>Counts the database commands EF Core runs in this process while it lives, by their first words.</summary>
internal sealed class CommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly ConcurrentDictionary<string, int> kinds = new();
    private readonly List<IDisposable> subscriptions = [];
    private int count;

    public CommandCounter()
    {
        subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
    }

    public int Count => count;

    /// <summary>Each kind of command and how often it ran per PUT.</summary>
    public IEnumerable<string> Kinds(int puts) =>
        kinds.OrderByDescending(k => k.Value).Select(k => $"{(double)k.Value / puts:F1}x {k.Key}");

    public void OnNext(DiagnosticListener value)
    {
        if (value.Name == DbLoggerCategory.Name)
        {
            lock (subscriptions)
            {
                subscriptions.Add(value.Subscribe(this));
            }
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key == RelationalEventId.CommandExecuted.Name && value.Value is CommandExecutedEventData data)
        {
            Interlocked.Increment(ref count);
            var text = data.Command.CommandText.Replace('\n', ' ');
            var from = text.IndexOf(" FROM ", StringComparison.OrdinalIgnoreCase);
            var key = from >= 0 ? text[from..Math.Min(text.Length, from + 40)].Trim() : text[..Math.Min(text.Length, 30)];
            kinds.AddOrUpdate(key, 1, (_, n) => n + 1);
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose()
    {
        lock (subscriptions)
        {
            subscriptions.ForEach(s => s.Dispose());
        }
    }
}
