namespace ToolTrace.Api.Common.Concurrency;

/// <summary>A response that carries the version of the one resource it describes.</summary>
public interface IVersionedResource
{
    string Version { get; }
}

public static class ETags
{
    /// <summary>
    /// Sends the <c>ETag</c> header with every single versioned resource the group returns (lists carry the version of
    /// each item in the body instead).
    /// </summary>
    public static RouteGroupBuilder WithETags(this RouteGroupBuilder group)
    {
        group.AddEndpointFilter(async (context, next) =>
        {
            object? result = await next(context);
            object? body = result is INestedHttpResult nested ? nested.Result : result;
            if (body is IValueHttpResult { Value: IVersionedResource resource })
            {
                context.HttpContext.Response.Headers.ETag = $"\"{resource.Version}\"";
            }

            return result;
        });

        return group;
    }
}
