// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What one person does on a boulder in a gym's section, through the services the pages and the app call.</summary>
internal sealed class ClimberKit
{
    public ClimberKit(WallTestHarness h, User who, IDbContextFactory<BlocwerkDbContext>? contexts = null, SectionNames? names = null)
    {
        names ??= new SectionNames(); // one a session, as registered
        contexts ??= h.DbContextFactory;
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var log = new ActivityLogService(contexts, current);
        Comments = new CommentService(contexts, current, log, NullLogger<CommentService>.Instance, sectionNames: names);
        Attempts = new AttemptService(contexts, current, NullLogger<AttemptService>.Instance);
        Feedback = new BoulderFeedbackService(contexts, current, NullLogger<BoulderFeedbackService>.Instance);
        Projects = new BoulderProjectService(contexts, current, Substitute.For<IKioskContext>(), Feedback, NullLogger<BoulderProjectService>.Instance);
        Videos = new BetaVideoService(contexts, current, log, h.BetaStorage, NullLogger<BetaVideoService>.Instance, sectionNames: names);
    }

    public CommentService Comments { get; }

    public AttemptService Attempts { get; }

    public BoulderFeedbackService Feedback { get; }

    public BetaVideoService Videos { get; }

    public BoulderProjectService Projects { get; }

    /// <summary>Every write a climber has there, by name.</summary>
    public Dictionary<string, Func<Task>> Writes(Guid boulderId) => new()
    {
        ["comment"] = () => Comments.AddCommentAsync(boulderId, "Nice one"),
        ["log"] = () => Attempts.LogAttemptAsync(boulderId, AttemptType.Send),
        ["rating"] = () => Feedback.SetRatingAsync(boulderId, 4),
        ["favourite"] = () => Feedback.SetFavoriteAsync(boulderId, true),
        ["project"] = () => Projects.SetProjectAsync(boulderId, true),
        ["video"] = () => AddVideoAsync(boulderId),
        ["video check"] = () => Videos.EnsureCanUploadAsync(boulderId),
    };

    public Task<BetaVideoInfo> AddVideoAsync(Guid boulderId) =>
        Videos.AddVideoFromFileAsync(boulderId, $"{Guid.NewGuid():N}.mp4", 10, "video/mp4", CaptureScenario.TinyJpeg(), "a.mp4");

    /// <summary>The conversion of every clip has ended this way.</summary>
    public static async Task ConvertedAsync(WallTestHarness h, BetaVideoEncodingStatus status = BetaVideoEncodingStatus.Ready)
    {
        await using var db = h.CreateContext();
        DateTimeOffset? cleanedAt = status == BetaVideoEncodingStatus.Ready ? DateTimeOffset.UtcNow : null;
        await db.BetaVideos.IgnoreQueryFilters().ExecuteUpdateAsync(s => s
            .SetProperty(v => v.EncodingStatus, status)
            .SetProperty(v => v.MetadataRemovedAt, cleanedAt));
    }

    /// <summary>How much of everything stands on the boulder.</summary>
    public static async Task<(int Comments, int Logs, int Ratings, int Videos)> CountAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return (await db.BoulderComments.CountAsync(c => c.BoulderId == boulderId), await db.Attempts.CountAsync(a => a.BoulderId == boulderId),
            await db.BoulderRatings.CountAsync(r => r.BoulderId == boulderId), await db.BetaVideos.CountAsync(v => v.BoulderId == boulderId));
    }
}
