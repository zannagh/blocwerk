// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Xunit.Sdk;

namespace Blocwerk.Core.Tests;

/// <summary>A <c>[Theory]</c> that needs the Postgres server of <see cref="PostgresTestDatabase"/> and is skipped without it. Marked Db=Postgres by itself.</summary>
[TraitDiscoverer(PostgresTraitDiscoverer.TypeName, PostgresTraitDiscoverer.AssemblyName)]
public sealed class PostgresTheoryAttribute : TheoryAttribute, ITraitAttribute
{
    public PostgresTheoryAttribute()
    {
        Skip = PostgresTestDatabase.SkipReason;
    }
}
