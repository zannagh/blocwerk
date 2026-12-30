using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Blocwerk.Core.Data;

/// <summary>
/// The context <c>dotnet ef</c> works with. It names no database of its own: a connection comes from
/// <see cref="ConnectionVariable"/> (or <c>dotnet ef</c>'s <c>--connection</c>), so a tool run can never reach a
/// database by default. Adding a migration needs no connection.
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<BlocwerkDbContext>
{
    /// <summary>The environment variable that holds the connection string for <c>dotnet ef database</c> commands.</summary>
    public const string ConnectionVariable = "BLOCWERK_DESIGN_DB";

    // The .invalid domain never resolves: without a connection, anything that opens one fails and names the variable.
    private const string NoDatabase = "Host=set-" + ConnectionVariable + ".invalid;Database=none;Username=none";

    public BlocwerkDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        var optionsBuilder = new DbContextOptionsBuilder<BlocwerkDbContext>();
        optionsBuilder.UseNpgsql(string.IsNullOrWhiteSpace(connection) ? NoDatabase : connection);
        return new BlocwerkDbContext(optionsBuilder.Options);
    }
}
