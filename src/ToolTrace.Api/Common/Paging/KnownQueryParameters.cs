using System.Reflection;
using Microsoft.AspNetCore.Mvc;

namespace ToolTrace.Api.Common.Paging;

public static class KnownQueryParameters
{
    /// <summary>
    /// Answers 400 to a query parameter the list request does not have, so a mistyped filter is not silently ignored
    /// and then mistaken for "everything matched". The allowed names are the request's <c>[FromQuery]</c> names.
    /// </summary>
    /// <typeparam name="TRequest">The <c>[AsParameters]</c> list request.</typeparam>
    public static RouteHandlerBuilder RejectUnknownQueryParameters<TRequest>(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        string[] known = [.. typeof(TRequest).GetProperties()
            .Select(property => property.GetCustomAttribute<FromQueryAttribute>()?.Name)
            .OfType<string>()];
        HashSet<string> lookup = new(known, StringComparer.OrdinalIgnoreCase);
        string message = $"Unknown query parameter. This list accepts: {string.Join(", ", known)}.";

        return builder.AddEndpointFilter(async (context, next) =>
            context.HttpContext.Request.Query.Keys.All(lookup.Contains)
                ? await next(context)
                : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["query"] = [message] }));
    }
}
