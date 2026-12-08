// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Blocwerk.Web;

/// <summary>
/// Shows the controller actions on the API-key surface (<see cref="OpenApiDescription"/>) to the API explorer: one
/// without <c>[ApiController]</c> is hidden from it by default, and would be missing from the OpenAPI document.
/// </summary>
internal sealed class OpenApiVisibleRoutes : IActionModelConvention
{
    public void Apply(ActionModel action)
    {
        var controllerTemplate = action.Controller.Selectors.FirstOrDefault()?.AttributeRouteModel?.Template;
        if (action.Selectors.Any(s => OpenApiDescription.IsCovered(
                AttributeRouteModel.CombineTemplates(controllerTemplate, s.AttributeRouteModel?.Template))))
        {
            action.ApiExplorer.IsVisible = true;
        }
    }
}
