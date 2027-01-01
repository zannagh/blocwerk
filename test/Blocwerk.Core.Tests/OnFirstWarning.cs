// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests;

/// <summary>A logger that does something in the middle of the code under test: on the first warning it writes.</summary>
/// <param name="act">What happens then, on the writing thread.</param>
internal sealed class OnFirstWarning<T>(Action act) : ILogger<T>
{
    private readonly TaskCompletionSource fired = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once the action ran.</summary>
    public Task Fired => fired.Task;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel == LogLevel.Warning && !fired.Task.IsCompleted)
        {
            act();
            fired.TrySetResult();
        }
    }
}
