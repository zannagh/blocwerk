// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Xunit.Abstractions;
using Xunit.Sdk;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Gives every <see cref="PostgresFactAttribute"/> and <see cref="PostgresTheoryAttribute"/> the mark Db=Postgres. CI's
/// Postgres job runs what has that mark, and no other job has a server.
/// </summary>
public sealed class PostgresTraitDiscoverer : ITraitDiscoverer
{
    public const string TypeName = "Blocwerk.Core.Tests.PostgresTraitDiscoverer";
    public const string AssemblyName = "Blocwerk.Core.Tests";

    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute) => [new("Db", "Postgres")];
}
