// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Two asks at once: the one that loses ends its transaction before it looks again on another connection.</summary>
public sealed class AccessRequestConnectionTests
{
    [PostgresFact]
    public async Task TheSecondLook_ComesAfterTheTransaction()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        await h.SeedWallAsync(holdCount: 1);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        var asker = await AccessRequestKit.StrangerAsync(h, "asker");
        var contexts = new RivalFactory(h, asker.Id);
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(asker);
        var service = new WallAccessRequestService(
            contexts, current, PublicWallsSwitch.On, null, NullLogger<WallAccessRequestService>.Instance, null, new MovableClock(AccessRequestKit.Start));

        var state = await service.RequestAsync(h.WallId, null, null, showsAccount: true);

        Assert.Equal(AccessRequestPhase.Pending, state.Phase);
        Assert.True(contexts.RivalWon);
        Assert.Equal([0, 0], contexts.OpenAtCreation); // the request's own context and the second look
        Assert.Single(await AccessRequestKit.RowsAsync(h));
    }

    // The same person's other request is stored just before this one saves.
    private sealed class RivalFactory(WallTestHarness h, Guid userId) : SaveChangesInterceptor, IDbContextFactory<BlocwerkDbContext>
    {
        private readonly OpenTransactions transactions = new();

        public List<int> OpenAtCreation { get; } = [];

        public bool RivalWon { get; private set; }

        public BlocwerkDbContext CreateDbContext()
        {
            OpenAtCreation.Add(transactions.Now);
            return TestDb.Create(h.DbContextFactory.ConnectionString, transactions, this);
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!RivalWon)
            {
                await using var db = h.CreateContext();
                db.WallAccessRequests.Add(new WallAccessRequest { WallId = h.WallId, UserId = userId, CreatedAt = AccessRequestKit.Start });
                await db.SaveChangesAsync(cancellationToken);
                RivalWon = true;
            }

            return result;
        }
    }
}
