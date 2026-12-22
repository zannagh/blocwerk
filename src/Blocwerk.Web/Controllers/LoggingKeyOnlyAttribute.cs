// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// <see cref="DeviceKeyOnlyAttribute"/> for the <see cref="BlocwerkPolicies.LoggingApiKey"/> routes: anything but a linked
/// device or a personal key allowed to log climbs gets a bare 404, and every answer is <c>no-store</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class LoggingKeyOnlyAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var http = context.HttpContext;
        http.Response.Headers.CacheControl = "no-store";
        if (!http.User.MayLogClimbs())
        {
            context.Result = new NotFoundResult();
        }
    }
}
