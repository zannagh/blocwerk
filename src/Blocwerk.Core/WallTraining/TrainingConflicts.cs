// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Two pages changing one training photo at the same moment. The database refuses one of them: PostgreSQL with a
/// serialization failure, any database with a stale concurrency token. Such a write is tried once more, on fresh rows.
/// </summary>
public static class TrainingConflicts
{
    public const string Message = "Another page changed this photo at the same moment. Try again.";

    /// <summary>Runs <paramref name="write"/>, and once more when the first try lost a conflict.</summary>
    public static async Task<T> RetryOnceAsync<T>(Func<Task<T>> write)
    {
        try
        {
            return await write();
        }
        catch (Exception ex) when (IsConflict(ex))
        {
            try
            {
                return await write();
            }
            catch (Exception again) when (IsConflict(again))
            {
                throw new TrainingRefusedException(Message);
            }
        }
    }

    /// <summary>Whether the exception, or one inside it, is a lost write conflict.</summary>
    public static bool IsConflict(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is DbUpdateConcurrencyException
                || e is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }
}
