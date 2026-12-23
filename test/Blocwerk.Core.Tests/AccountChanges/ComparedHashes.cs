// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The real hasher, remembering how often each stored hash was compared with an entry.</summary>
internal sealed class ComparedHashes : IPasswordService
{
    private readonly PasswordService inner = new();
    private readonly ConcurrentDictionary<string, int> compared = new();

    public int With(string hash) => compared.GetValueOrDefault(hash);

    public string Hash(string password) => inner.Hash(password);

    public bool Verify(string hash, string password)
    {
        compared.AddOrUpdate(hash, 1, (_, count) => count + 1);
        return inner.Verify(hash, password);
    }
}
