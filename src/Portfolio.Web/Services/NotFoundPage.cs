using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace Portfolio.Web.Services;

public static class NotFoundPage
{
    /// <summary>The page that renders the styled not-found response for a disabled section.</summary>
    public const string Path = "/not-found";

    internal const string GatedItem = "lcv:section-gated";

    /// <summary>
    /// Shows <see cref="Path"/> for the empty 404 of a public page address: a page of a section the template does not have
    /// (<see cref="SectionGateFilter"/>) and an address no page matches (/nope, /talks/x). Everything else is left exactly as it
    /// was: /setup and /admin (which must not confirm what exists), /uploads, an address with a file extension (a missing image or
    /// file), other status codes, non-GET requests and responses that carry a body (a missing project) keep their plain 404.
    /// </summary>
    public static IApplicationBuilder UseNotFoundPage(this IApplicationBuilder app) =>
        app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            if (http.Response.StatusCode != StatusCodes.Status404NotFound
                || !(http.Items.ContainsKey(GatedItem) || IsPublicPageAddress(http.Request.Path))
                || !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)))
                return;

            var original = (http.Request.Path, http.Request.QueryString, http.Request.PathBase);
            http.Features.Set<IStatusCodeReExecuteFeature>(new StatusCodeReExecuteFeature
            {
                OriginalPathBase = original.PathBase.Value ?? "",
                OriginalPath = original.Path.Value ?? "",
                OriginalQueryString = original.QueryString.HasValue ? original.QueryString.Value : null,
            });
            http.SetEndpoint(null);
            http.Features.Get<IRouteValuesFeature>()?.RouteValues.Clear();
            http.Request.Path = Path;
            http.Request.QueryString = QueryString.Empty;
            try
            {
                await context.Next(http);
            }
            finally
            {
                http.Features.Set<IStatusCodeReExecuteFeature?>(null);
                http.Request.Path = original.Path;
                http.Request.QueryString = original.QueryString;
                http.Request.PathBase = original.PathBase;
            }
        });

    private static readonly string[] PlainPrefixes = ["/admin", "/setup", "/uploads", "/health"];

    private static bool IsPublicPageAddress(PathString path)
    {
        if (!path.HasValue || string.Equals(path.Value, Path, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var prefix in PlainPrefixes)
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        return !System.IO.Path.HasExtension(path.Value);
    }
}
