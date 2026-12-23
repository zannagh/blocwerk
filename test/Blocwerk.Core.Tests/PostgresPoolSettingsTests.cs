// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Blocwerk.Core.Tests;

/// <summary>The app's own limits on its database connections, and that a deployment can set others.</summary>
public class PostgresPoolSettingsTests
{
    [Fact]
    public void WithoutSettings_TheAppHoldsAtMost60Connections_AndClosesIdleOnesAfter30Seconds()
    {
        var pool = Pool(new());

        Assert.Equal(60, pool.MaxPoolSize);
        Assert.Equal(30, pool.ConnectionIdleLifetime);
    }

    [Fact]
    public void Settings_ReplaceTheDefaults()
    {
        var pool = Pool(new()
        {
            ["Blocwerk:Postgres:MaxPoolSize"] = "25",
            ["Blocwerk:Postgres:IdleLifetimeSeconds"] = "120",
        });

        Assert.Equal(25, pool.MaxPoolSize);
        Assert.Equal(120, pool.ConnectionIdleLifetime);
    }

    [Fact]
    public void OptionsWrittenIntoTheConnectionString_WinOverTheDefaults()
    {
        var pool = Pool(new()
        {
            ["Blocwerk:Postgres:Database"] = "blocwerk;Maximum Pool Size=80;Connection Idle Lifetime=300",
        });

        Assert.Equal("blocwerk", pool.Database);
        Assert.Equal(80, pool.MaxPoolSize);
        Assert.Equal(300, pool.ConnectionIdleLifetime);
    }

    private static NpgsqlConnectionStringBuilder Pool(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new NpgsqlConnectionStringBuilder(new BlocwerkSettings(configuration).Postgres.ConnectionString);
    }
}
