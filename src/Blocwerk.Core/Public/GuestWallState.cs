// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.Public;

/// <summary>What decides how a guest page of one wall looks, besides the wall itself. It holds user ids and stays on the server.</summary>
/// <param name="Credits">Who set which boulder.</param>
/// <param name="People">Everybody around the wall and whether they are shown.</param>
/// <param name="Reported">The boulders a report is open about.</param>
/// <param name="Leaderboard">Whether visitors see the leaderboard.</param>
public sealed record GuestWallState(PublicSetterCredits Credits, IReadOnlyList<GuestPerson> People, IReadOnlyList<Guid> Reported, bool Leaderboard)
{
    /// <summary>A hash that differs when a page has to be read again.</summary>
    /// <param name="gone">How many rows of the open page may not be shown any more.</param>
    /// <returns>The stamp.</returns>
    public string Stamp(int gone)
    {
        var lines = Credits.People.OrderBy(b => b.Key).Select(b => $"{b.Key:N}{string.Join(',', b.Value)}")
            .Concat(People.Select(p => $"{p.Id:N}{p.Showing}{p.Name}|{string.Join('|', p.Aliases)}"))
            .Concat(Reported.Order().Select(r => $"{r:N}"))
            .Append($"{gone} {Leaderboard}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }
}
