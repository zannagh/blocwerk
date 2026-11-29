// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>The real hasher, counting the verifies: every answer of the sign-in must cost the same one.</summary>
internal sealed class CountingPasswordService : IPasswordService
{
    private readonly PasswordService inner = new();
    private int verifies;

    public int Verifies => Volatile.Read(ref verifies);

    public string Hash(string password) => inner.Hash(password);

    public bool Verify(string hash, string password)
    {
        Interlocked.Increment(ref verifies);
        return inner.Verify(hash, password);
    }
}
