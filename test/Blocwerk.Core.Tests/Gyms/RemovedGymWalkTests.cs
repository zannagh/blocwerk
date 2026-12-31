// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Every method of every gym service, which is what the app's routes and the website's pages call, with the ids of a
/// deleted gym: as a climber, a former gym admin, an app admin and nobody. None answers anything of it, and none
/// writes to it.
/// </summary>
public sealed class RemovedGymWalkTests
{
    // The climber's own log, which keeps its names.
    private static readonly string[] OwnLog = [nameof(IGymAscentService)];

    // The app admins' record of what was done to a gym outlives it, as it did before gyms could be stripped.
    private static readonly (Type, string) AdminRecord = (typeof(IGymHandOverService), nameof(IGymHandOverService.LogAsync));

    private static readonly Type[] Services = typeof(IGymService).Assembly.GetExportedTypes()
        .Where(t => t.IsInterface && t.Name.EndsWith("Service", StringComparison.Ordinal) && t.Namespace!.StartsWith("Blocwerk.Core.Gyms", StringComparison.Ordinal))
        .OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();

    [Theory]
    [InlineData("climber")]
    [InlineData("former admin")]
    [InlineData("app admin")]
    [InlineData("guest")]
    public async Task NoServiceAnswersOrChangesAnything(string who)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await w.RemoveAsync(h);
        var user = who switch { "climber" => w.Climber, "former admin" => w.Gym.Owner, "app admin" => w.Admin, _ => null };
        await using var provider = Provider(h, user);
        var before = await RemovedGymRows.ReadAsync(h);
        var (answers, unexpected) = await WalkAsync(provider, w);
        var leaks = answers.Where(x => new[] { "Blockhaus", "Cave", "Red one", w.Gym.SectionId.ToString(), w.Gym.BoulderId.ToString() }.Any(x.Value.Contains))
            .Select(x => $"{x.Key}: {x.Value}").ToList();
        Assert.True(unexpected.Count == 0, "Failed instead of refusing:\n" + string.Join('\n', unexpected));

        var reader = new PublicGymReader(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On));
        foreach (var method in typeof(PublicGymReader).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if ((await AnswerAsync(reader, method, w)).Answer is { } answer && (answer.Contains("Cave") || answer.Contains("Red one")))
            {
                leaks.Add($"PublicGymReader.{method.Name}: {answer}");
            }
        }

        Assert.True(leaks.Count == 0, string.Join(Environment.NewLine, leaks));
        Assert.Equal(before, await RemovedGymRows.ReadAsync(h));
    }

    // The same calls on the gym before it is deleted: they answer, so the walk above is not one of refused arguments.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheWalk_GetsAnswersFromALiveGym(bool appAdmin)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await using var provider = Provider(h, appAdmin ? w.Admin : w.Gym.Owner);

        var (answers, unexpected) = await WalkAsync(provider, w);

        Assert.True(unexpected.Count == 0, "Failed instead of answering or refusing:\n" + string.Join('\n', unexpected));
        string[] must = appAdmin
            ? ["IGymService.GetAsync", "IGymService.ListAsync", "IGymHandOverService.GymsAsync", "IGymHandOverService.PreviewDeleteAsync"]
            : ["IGymService.GetAsync", "IGymService.MineAsync", "IGymService.MembersAsync", "IGymSectionService.ListAsync", "IGymMapService.DraftAsync"];
        Assert.All(must, name => Assert.True(answers.ContainsKey(name), $"{name} did not answer"));
    }

    private static async Task<(Dictionary<string, string> Answers, List<string> Unexpected)> WalkAsync(ServiceProvider provider, RemovedGymWorld w)
    {
        var (answers, unexpected) = (new Dictionary<string, string>(), new List<string>());
        var walked = 0;
        foreach (var service in Services.Where(s => !OwnLog.Contains(s.Name)))
        {
            var instance = provider.GetRequiredService(service);
            foreach (var method in service.GetMethods().Where(m => !m.IsSpecialName && !AdminRecord.Equals((service, m.Name))))
            {
                walked++;
                var (answer, failure) = await AnswerAsync(instance, method, w);
                if (answer is not null)
                {
                    answers[$"{service.Name}.{method.Name}"] = answer;
                }
                else if (failure is not null)
                {
                    unexpected.Add($"{service.Name}.{method.Name}: {failure.GetType().Name}: {failure.Message}");
                }
            }
        }

        Assert.True(walked > 60, $"Only {walked} methods were walked");
        return (answers, unexpected);
    }

    [Theory]
    [InlineData("climber")]
    [InlineData("former admin")]
    [InlineData("app admin")]
    [InlineData("guest")]
    public async Task NoGymPageShowsAnythingOfIt(string who)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await w.RemoveAsync(h);
        var user = who switch { "climber" => w.Climber, "former admin" => w.Gym.Owner, "app admin" => w.Admin, _ => null };
        await using var provider = Provider(h, user);
        var ids = new Dictionary<string, Guid> { ["GymId"] = w.Gym.GymId, ["SectionId"] = w.Gym.SectionId, ["BoulderId"] = w.Gym.BoulderId };
        var pages = typeof(Web.Components.Pages.Gyms.GymPage).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>().Select(r => (Page: t, Route: r.Template)))
            .Where(p => p.Route.Contains("/gyms/{GymId", StringComparison.Ordinal))
            .ToList();

        Assert.True(pages.Count >= 14, $"Only {pages.Count} gym pages were found");
        foreach (var (page, route) in pages)
        {
            var given = ids.Where(i => route.Contains($"{{{i.Key}:")).ToDictionary(i => i.Key, i => (object?)i.Value);
            var path = given.Aggregate(route.TrimStart('/'), (at, i) => at.Replace($"{{{i.Key}:guid}}", i.Value!.ToString()));
            var render = typeof(RemovedGymWalkTests).GetMethod(nameof(HtmlAsync), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(page);
            string html;
            try
            {
                html = await (Task<string>)render.Invoke(null, [h, user, path, given, provider])!;
            }
            catch (UnauthorizedAccessException) when (user is null)
            {
                // A page behind the sign-in: a guest is sent to sign in before it is made.
                Assert.NotNull(page.GetCustomAttribute<AuthorizeAttribute>());
                continue;
            }

            Assert.All(["Blockhaus", "Cave", "Red one"], name => Assert.False(html.Contains(name), $"{route} shows {name}: {html}"));
        }
    }

    private static async Task<string> HtmlAsync<TPage>(
        WallTestHarness h, User? who, string path, Dictionary<string, object?> parameters, ServiceProvider provider)
        where TPage : IComponent =>
        (await GymPageKit.RenderAsync<TPage>(
            h, who, path, parameters, maps: provider.GetRequiredService<IGymMapService>(),
            plans: provider.GetRequiredService<Core.Gyms.Plan.ISettingPlanService>(),
            preferences: provider.GetRequiredService<IGymPreferenceService>(),
            sections: provider.GetRequiredService<IGymSectionService>())).Html;

    private static ServiceProvider Provider(WallTestHarness h, User? who)
    {
        var current = who is null ? VisitorContentWorld.Nobody() : Substitute.For<ICurrentUserService>();
        if (who is not null)
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        var services = new ServiceCollection().AddLogging().AddSingleton(current).AddSingleton(PublicWallsSwitch.On)
            .AddSingleton(new DataDocumentStore()).AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory)
            .AddSingleton(h.RootContextFactory).AddSingleton(Substitute.For<IPushNotificationService>())
            .AddSingleton(Substitute.For<IEmailSender>()).AddSingleton(Substitute.For<IBetaVideoStorage>()).AddSingleton(new Configuration.BlocwerkSettings()).AddSingleton(TimeProvider.System);
        foreach (var service in Services)
        {
            var implementation = service.Assembly.GetTypes().First(t => t is { IsClass: true, IsAbstract: false } && service.IsAssignableFrom(t));
            services.AddSingleton(service, p => ActivatorUtilities.CreateInstance(p, implementation));
            StandIns(services, implementation);
        }

        return services.BuildServiceProvider();
    }

    private static void StandIns(IServiceCollection services, Type implementation)
    {
        foreach (var wanted in implementation.GetConstructors().SelectMany(c => c.GetParameters()).Select(x => x.ParameterType))
        {
            if (wanted.IsInterface && !wanted.IsGenericType && !Services.Contains(wanted) && services.All(s => s.ServiceType != wanted))
            {
                services.AddSingleton(wanted, Substitute.For([wanted], []));
            }
        }
    }

    // No answer and no failure: it refused, in one of the ways a service says no. Anything else is a failure.
    private static async Task<(string? Answer, Exception? Failure)> AnswerAsync(object instance, MethodInfo method, RemovedGymWorld w)
    {
        try
        {
            var task = (Task)method.Invoke(instance, RemovedGymArguments.For(method, w))!;
            await task;
            var result = method.ReturnType.IsGenericType ? method.ReturnType.GetProperty("Result")!.GetValue(task) : null;
            return (JsonSerializer.Serialize(result, new JsonSerializerOptions { ReferenceHandler = ReferenceHandler.IgnoreCycles }), null);
        }
        catch (Exception e)
        {
            var thrown = e is TargetInvocationException { InnerException: { } inner } ? inner : e;
            var ours = thrown.Source?.StartsWith("Blocwerk", StringComparison.Ordinal) == true;
            var refused = thrown is UnauthorizedAccessException or UserFacingException
                || (thrown is InvalidOperationException or KeyNotFoundException && ours && thrown.Message.Contains("not", StringComparison.OrdinalIgnoreCase));
            return (null, refused ? null : thrown);
        }
    }
}
