// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the browser says about a failed script becomes a line of the log: one line, short, and not without end.</summary>
public sealed class EditorWatchTests
{
    [Fact]
    public async Task AFailedScript_IsInTheLog_OnOneShortLine_TenTimesAtMost()
    {
        var log = new Lines();
        await using var copy = await PageCopy.OpenAsync<EditorWatch>(
            _ => new Dictionary<string, object?> { [nameof(EditorWatch.WallId)] = EditorWall.WallId, [nameof(EditorWatch.Editing)] = true },
            services => services.AddSingleton<ILoggerProvider>(log));

        for (var i = 0; i < 12; i++)
        {
            await copy.ScriptAsync("fail", nameof(EditorWatch.ScriptFailed), "x is null " + new string('x', 5000) + "\r\n[ERR] forged", "viewport.js:12");
        }

        Assert.Equal(10, log.Written.Count);
        Assert.All(log.Written, line =>
        {
            Assert.StartsWith($"Error A script failed in the old wall editor on wall {EditorWall.WallId}: x is null", line, StringComparison.Ordinal);
            Assert.EndsWith("at viewport.js:12", line, StringComparison.Ordinal);
            Assert.DoesNotContain('\n', line);
            Assert.InRange(line.Length, 300, 500);
        });
    }

    private sealed class Lines : ILoggerProvider, ILogger
    {
        public List<string> Written { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Add($"{logLevel} {formatter(state, exception)}");

        public void Dispose()
        {
        }
    }
}
