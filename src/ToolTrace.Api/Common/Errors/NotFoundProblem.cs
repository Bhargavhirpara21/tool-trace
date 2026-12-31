using Microsoft.AspNetCore.Http.HttpResults;

namespace ToolTrace.Api.Common.Errors;

/// <summary>
/// The 404 of a resource that does not exist. It always names the resource and its id ("Tool 999 was not found."), so a
/// client can tell a missing entity from a route that does not exist (whose 404 says no endpoint matches).
/// </summary>
public static class NotFoundProblem
{
    /// <summary>The 404 ProblemDetails for <paramref name="resource"/> <paramref name="id"/>.</summary>
    public static ProblemHttpResult For(string resource, int id) =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: Detail(resource, id));

    /// <summary>The same for an account, whose id is a GUID.</summary>
    public static ProblemHttpResult For(string resource, Guid id) =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: $"{resource} {id} was not found.");

    /// <summary>The <c>detail</c> of that 404, e.g. <c>Tool 999 was not found.</c></summary>
    public static string Detail(string resource, int id) => $"{resource} {id} was not found.";

    /// <summary>The <c>detail</c> of a 404 for a path no endpoint matches.</summary>
    public static string UnmatchedRouteDetail(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return $"No endpoint matches {request.Method} {request.Path}.";
    }
}
