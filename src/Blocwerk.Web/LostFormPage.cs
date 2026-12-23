// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Blocwerk.Web;

/// <summary>
/// What a browser shows when a form was refused because its security token no longer fits the browser's cookies (they were
/// cleared, or somebody signed in or out in another tab). Without a body the page is blank. The status stays
/// 400, and only a page navigation gets it: the API and the offline queue keep their empty answer.
/// </summary>
/// <remarks>The token is checked before the action runs, so the notice may say that nothing was changed.</remarks>
public sealed class LostFormPage : IAlwaysRunResultFilter
{
    private const string Cause = "This form no longer fits your browser's cookies. That happens when the browser clears them or "
        + "doesn't accept them, or when you signed in or out in another tab. ";

    private static readonly object Refused = new();

    /// <inheritdoc/>
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is IAntiforgeryValidationFailedResult)
        {
            context.HttpContext.Items[Refused] = true;
        }
    }

    /// <inheritdoc/>
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    /// <summary>Writes the page when <paramref name="http"/> is a form whose token was refused and that has no answer yet.</summary>
    public static Task WriteAsync(HttpContext http)
    {
        if (http.Response.StatusCode != StatusCodes.Status400BadRequest
            || !http.Items.ContainsKey(Refused)
            || http.Response.ContentType is not null
            || !KioskErrorRecovery.IsDocumentNavigation(http.Request))
        {
            return Task.CompletedTask;
        }

        http.Response.Headers.CacheControl = "no-store";
        http.Response.ContentType = "text/html; charset=utf-8";
        var form = FormOf(http.Request);

        // The sign-up page sends its form once the account is there: a second sign-up would only be refused.
        return http.Response.WriteAsync(form is not null && form.AbsolutePath.Equals("/signup", StringComparison.OrdinalIgnoreCase)
            ? NoticeMarkup.Page("Please sign in once more", Cause + "Your account is ready.", "/oauth-select" + form.Query, "Sign in")
            : NoticeMarkup.Page(
                "Please try that once more",
                Cause + "Nothing was changed.",
                form?.PathAndQuery ?? "/",
                form is null ? "Back to Blocwerk" : "Back to the form"));
    }

    /// <summary>The page the form was on, if the browser names one of ours. It is loaded anew, with a new cookie.</summary>
    private static Uri? FormOf(HttpRequest request)
    {
        return Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var from)
            && string.Equals(from.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase)
            && !from.PathAndQuery.StartsWith("//", StringComparison.Ordinal)
                ? from
                : null;
    }
}
