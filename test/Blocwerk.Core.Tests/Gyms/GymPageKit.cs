// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections;
using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Renders a gym page as one signed-in person over the real gym services, and keeps the component instances: a test
/// reads the markup, drives the page's handlers and searches what the components hold.
/// </summary>
internal sealed class GymPageKit : IComponentActivator
{
    private readonly List<IComponent> made = [];

    private GymPageKit(string path)
    {
        Navigation = new SiteNavigation(path);
    }

    public string Html { get; private set; } = string.Empty;

    /// <summary>The page's HTML as it is now, for a test that taps while it is open.</summary>
    public Func<string> HtmlNow { get; private set; } = () => string.Empty;

    /// <summary>The live session as the page's circuit knows it.</summary>
    public SessionState Sessions { get; private set; } = null!;

    public NavigationManager Navigation { get; }

    /// <summary>Renders <typeparamref name="TPage"/> at <paramref name="path"/> as <paramref name="who"/>.</summary>
    public static async Task<GymPageKit> RenderAsync<TPage>(
        WallTestHarness h, User? who, string path, Dictionary<string, object?>? parameters = null, PublicWallsSwitch? publicWalls = null,
        IGymAscentService? ascents = null, IGymService? gyms = null, IWallService? walls = null, IGymRequestService? requests = null, Func<GymPageKit, Task>? whileOpen = null, ISectionBoulderService? boulders = null,
        IKioskContext? kiosk = null, IGymClaimService? claims = null, IGymMapService? maps = null, IJSRuntime? js = null, HttpContext? http = null, ISectionStyleService? styles = null,
        Blocwerk.Core.Gyms.Levels.IGymGradeLevelService? levels = null, IGymPreferenceService? preferences = null,
        Blocwerk.Core.Gyms.Plan.ISettingPlanService? plans = null, IGymSectionService? sections = null, Action<IServiceCollection>? more = null,
        Blocwerk.Core.Allowances.IWallAllowanceService? allowances = null,
        bool settled = true)
        where TPage : IComponent
    {
        var current = who is null ? VisitorContentWorld.Nobody() : Substitute.For<ICurrentUserService>();
        if (who is not null)
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        publicWalls ??= PublicWallsSwitch.On;
        var kit = new GymPageKit(path);
        var climber = who is null ? null : new ClimberKit(h, who);
        ISessionService sessions = who is null ? Substitute.For<ISessionService>() : GymKit.SessionsAs(h, who);
        kit.Sessions = new SessionState(sessions);
        var services = new ServiceCollection();
        if (js is not null)
        {
            services.AddSingleton(js);
        }

        if (plans is not null)
        {
            services.AddSingleton(plans);
        }

        if (preferences is not null)
        {
            services.AddSingleton(preferences);
        }

        services.AddLogging().AddHttpContextAccessor().AddSingleton(TimeProvider.System)
            .AddSingleton(current).AddSingleton<IComponentActivator>(kit).AddSingleton(sessions).AddSingleton(kit.Sessions)
            .AddSingleton(gyms ?? GymKit.ServiceAs(h, who, publicWalls)).AddSingleton<IGymInvitationService>(GymKit.ServiceAs(h, who, publicWalls)).AddSingleton(publicWalls)
            .AddSingleton(requests ?? (who is null ? Substitute.For<IGymRequestService>() : GymKit.RequestsAs(h, who)))
            .AddSingleton(allowances ?? Substitute.For<Blocwerk.Core.Allowances.IWallAllowanceService>())
            .AddSingleton<IGymHandOverService>(_ => GymKit.HandOversAs(h, who!))
            .AddSingleton(claims ?? (who is null ? Substitute.For<IGymClaimService>() : new GymClaimService(
                h.DbContextFactory, current, GymKit.HandOversAs(h, who), Microsoft.Extensions.Logging.Abstractions.NullLogger<GymClaimService>.Instance, null, kiosk)))
            .AddSingleton(ascents ?? new GymAscentService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<GymAscentService>.Instance))
            .AddSingleton(boulders ?? new SectionBoulderService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<SectionBoulderService>.Instance))
            .AddSingleton<Blocwerk.Core.Gyms.Levels.IGymGradeLevelService>(_ => levels ?? GradeLevelKit.LevelsAs(h, who!))
            .AddSingleton(styles ?? (who is null ? Substitute.For<ISectionStyleService>() : StyleKit.StylesAs(h, who)))
            .AddSingleton(sections ?? (who is null ? Substitute.For<IGymSectionService>() : SectionKit.SectionsAs(h, who)))
            .AddSingleton<IAttemptService>(new AttemptService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<AttemptService>.Instance))
            .AddSingleton<Blocwerk.Core.Services.Sessions.IPastSessionChangeService>(new Blocwerk.Core.Services.Sessions.PastSessionChangeService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<Blocwerk.Core.Services.Sessions.PastSessionChangeService>.Instance))
            .AddSingleton<IProgressionService>(new ProgressionService(h.DbContextFactory, current, walls ?? Substitute.For<IWallService>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<ProgressionService>.Instance))
            .AddSingleton<Blocwerk.Core.Services.Activities.ILogMoveService>(new Blocwerk.Core.Services.Activities.LogMoveService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<Blocwerk.Core.Services.Activities.LogMoveService>.Instance))
            .AddSingleton<IBoulderFeedbackService>(new BoulderFeedbackService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<BoulderFeedbackService>.Instance))
            .AddSingleton<IGradeVoteService>(new GradeVoteService(h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<GradeVoteService>.Instance))
            .AddSingleton<IGradeDisputeReader>(new GradeDisputeReader(h.DbContextFactory, current))
            .AddSingleton<RootDbContextFactory>(h.RootContextFactory)
            .AddSingleton(who is null ? Substitute.For<IGymReportService>() : GymSectionReportTests.ReportsAs(h, who))
            .AddSingleton(who is null ? Substitute.For<IGymBarService>() : GymBarTests.BarsAs(h, who))
            .AddSingleton(climber?.Comments as ICommentService ?? Substitute.For<ICommentService>())
            .AddSingleton(climber?.Videos as IBetaVideoService ?? Substitute.For<IBetaVideoService>())
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory).AddSingleton(walls ?? Substitute.For<IWallService>())
            .AddSingleton(kiosk ?? Substitute.For<IKioskContext>())
            .AddSingleton(maps ?? Substitute.For<IGymMapService>())
            .AddSingleton<IGymPlanPictureService>(new GymPlanPictureService(
                h.DbContextFactory, current, Microsoft.Extensions.Logging.Abstractions.NullLogger<GymPlanPictureService>.Instance, kiosk))
            .AddSingleton(kit.Navigation).AddSupplyValueFromQueryProvider()
            .AddSingleton(new PublicGymReader(new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls)))
            .AddCascadingValue(_ => http ?? new DefaultHttpContext());
        more?.Invoke(services);
        await using var renderer = new InteractiveHtmlRenderer(new GuestPageServices(services.BuildServiceProvider()));
        kit.HtmlNow = settled
            ? await renderer.RenderLiveAsync<TPage>(parameters ?? [])
            : await renderer.BeginLiveAsync<TPage>(parameters ?? []);
        kit.Html = kit.HtmlNow();
        if (whileOpen is not null)
        {
            // On the renderer's own thread, as a tap arrives: only there may a component draw itself again.
            await renderer.Dispatcher.InvokeAsync(() => whileOpen(kit));
        }

        return kit;
    }

    public IComponent CreateInstance(Type componentType)
    {
        var component = (IComponent)Activator.CreateInstance(componentType)!;
        made.Add(component);
        return component;
    }

    /// <summary>The rendered instance of <typeparamref name="T"/>.</summary>
    public T The<T>() => made.OfType<T>().Single();

    /// <summary>As a tap on one of its buttons: the handler runs as the component's own event, which draws it again.</summary>
    public Task TapAsync<T>(Func<T, Task> handler, Func<T, bool>? which = null)
        where T : IComponent
    {
        var component = made.OfType<T>().Last(c => which?.Invoke(c) != false);
        return EventCallback.Factory.Create(component, () => handler(component)).InvokeAsync();
    }

    /// <summary>Every string, id and name the rendered components of this app hold in their fields and properties, two levels deep.</summary>
    public string State()
    {
        var found = new List<string>();
        foreach (var component in made.Where(c => c.GetType().Namespace?.StartsWith("Blocwerk", StringComparison.Ordinal) == true))
        {
            Collect(component, 0, found);
        }

        return string.Join('\n', found);
    }

    // The site at its root: where a page sends its reader is read from Uri.
    private sealed class SiteNavigation : NavigationManager
    {
        public SiteNavigation(string path) => Initialize("http://localhost/", "http://localhost/" + path);

        protected override void NavigateToCore(string uri, bool forceLoad) => Uri = ToAbsoluteUri(uri).ToString();

        protected override void NavigateToCore(string uri, NavigationOptions options) => NavigateToCore(uri, options.ForceLoad);
    }

    private static void Collect(object? value, int depth, List<string> found)
    {
        if (value is null or Delegate or IServiceProvider || depth > 3)
        {
            return;
        }

        if (value is string or Guid or Enum || value.GetType().IsPrimitive)
        {
            found.Add(value.ToString()!);
            return;
        }

        if (value is IEnumerable many)
        {
            foreach (var item in many)
            {
                Collect(item, depth + 1, found);
            }

            return;
        }

        // Data only: a component, an entity or one of the gym read models. The services a page was given hold no page state.
        var type = value.GetType();
        var data = value is IComponent || type.Namespace == "Blocwerk.Core.Entities"
            || (type.Namespace == "Blocwerk.Core.Gyms" && !type.Name.EndsWith("Service", StringComparison.Ordinal));
        if (!data)
        {
            return;
        }

        foreach (var field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            Collect(field.GetValue(value), depth + 1, found);
        }
    }
}
