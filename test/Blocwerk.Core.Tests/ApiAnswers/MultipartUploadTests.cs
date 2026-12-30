// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using System.Reflection;
using Blocwerk.Core.Tests.WallTraining;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// Uploads that read their multipart body themselves. Without <see cref="DisableFormValueModelBindingAttribute"/> MVC reads the
/// whole body before the action runs, and the upload fails with "Unexpected end of Stream". Only a real request shows that.
/// </summary>
public sealed class MultipartUploadTests
{
    [Fact]
    public async Task ATrainingPhoto_IsStored_AndAnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(h.Owner);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<ITrainingProjectService>(s.Projects())
            .AddSingleton(s.Settings));
        s.ActAs(s.Trainer);
        var photo = new ByteArrayContent(DrawnPhoto.Jpeg());
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var form = new MultipartFormDataContent { { photo, "photo", "wall.jpg" } };

        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/wall-training/projects", form);

        await using var db = h.CreateContext();
        Assert.Equal(s.Trainer.Id, (await db.TrainingProjects.SingleAsync()).OwnerUserId);
    }

    [Fact]
    public void EveryActionThatReadsItsMultipartBody_KeepsMvcFromReadingItFirst()
    {
        var uploads = typeof(ApiErrorResponse).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any() && MultipartCalls.ReachReader(m))
            .ToList();

        // That the search finds them: directly, and through a helper of a helper.
        Assert.Contains(uploads, m => m.DeclaringType == typeof(MeWallTrainingController));
        Assert.Contains(uploads, m => m.DeclaringType == typeof(DeviceGymBetaVideosController));
        Assert.Contains(uploads, m => m.DeclaringType == typeof(WallCapturesController));

        var open = uploads.Where(m => !Keeps(m) && !Keeps(m.DeclaringType!)).Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToList();
        Assert.True(open.Count == 0, $"Add [DisableFormValueModelBinding] to: {string.Join(", ", open)}");
    }

    private static bool Keeps(MemberInfo member) => member.IsDefined(typeof(DisableFormValueModelBindingAttribute), inherit: true);
}
