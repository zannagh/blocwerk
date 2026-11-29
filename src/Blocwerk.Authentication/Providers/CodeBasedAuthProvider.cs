using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Authentication.Providers;

/// <summary>
/// The codes <c>/oauth-callback</c> received: which provider each came from and the state of the round trip it
/// arrived on. A code is spent once.
/// </summary>
public class CodeBasedAuthProvider
{
    public CodeBasedAuthProvider()
    {
        RecurringTask.Create(
            () => Codes.Clear(),
            TimeSpan.FromMinutes(10),
            CancellationToken.None);
    }

    private ConcurrentDictionary<string, (string Provider, string State)> Codes { get; } = new(StringComparer.Ordinal);

    public void AddCodeIdentityProvider(string code, string provider, string state = "")
    {
        Codes.TryAdd(code, (provider, state));
    }

    public bool GetIdentityProviderByCode(string code, [MaybeNullWhen(false)] out string? provider)
    {
        provider = null;
        if (!Codes.TryRemove(code, out var entry))
        {
            return false;
        }

        provider = entry.Provider;
        return true;
    }

    /// <summary>
    /// Spends <paramref name="code"/>: its provider, when it arrived on the round trip of <paramref name="state"/>;
    /// otherwise false. A code presented with another state is spent all the same, so it cannot be tried again.
    /// </summary>
    public bool TryTakeForState(string code, string state, [NotNullWhen(true)] out string? provider)
    {
        provider = null;
        if (string.IsNullOrEmpty(state)
            || !Codes.TryRemove(code, out var entry)
            || !string.Equals(entry.State, state, StringComparison.Ordinal))
        {
            return false;
        }

        provider = entry.Provider;
        return true;
    }
}
