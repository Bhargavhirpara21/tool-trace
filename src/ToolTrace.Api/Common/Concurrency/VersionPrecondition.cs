using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace ToolTrace.Api.Common.Concurrency;

/// <summary>
/// Which version of a resource the caller has seen: the <c>If-Match</c> header of a write (RFC 9110 §13.1.1). A write
/// that would replace fields states it, so it cannot silently undo a change the caller never saw.
/// </summary>
public sealed class VersionPrecondition
{
    public const string RequiredDetail =
        "This operation needs an If-Match header with the ETag of the resource. Read the resource first, then send " +
        "its ETag (the quoted \"version\" value).";

    private readonly IReadOnlyList<string>? _versions;

    private VersionPrecondition(IReadOnlyList<string>? versions) => _versions = versions;

    /// <summary><c>If-Match: *</c>: the caller accepts whatever version is there.</summary>
    public static VersionPrecondition Any { get; } = new((IReadOnlyList<string>?)null);

    public static VersionPrecondition Of(string version) => new([version]);

    /// <summary>
    /// Reads the header. <c>null</c> when there is none; a header that is not a list of quoted ETags matches nothing.
    /// </summary>
    public static VersionPrecondition? FromHeader(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        if (header.Trim() == "*")
        {
            return Any;
        }

        // If-Match compares strongly, so a weak validator (W/"...") never matches.
        return new VersionPrecondition(EntityTagHeaderValue.TryParseList([header], out IList<EntityTagHeaderValue>? tags)
            ? [.. tags.Where(tag => !tag.IsWeak).Select(tag => tag.Tag.ToString().Trim('"'))]
            : []);
    }

    /// <summary>Throws <see cref="StaleResourceException"/> (412) unless the caller has seen <paramref name="current"/>.</summary>
    public void Require(string resource, string current)
    {
        if (_versions is not null && !_versions.Contains(current, StringComparer.Ordinal))
        {
            throw new StaleResourceException(resource);
        }
    }

    /// <summary>428 Precondition Required (RFC 6585): the write was sent without <c>If-Match</c>.</summary>
    public static ProblemHttpResult Missing() =>
        TypedResults.Problem(statusCode: StatusCodes.Status428PreconditionRequired, detail: RequiredDetail);
}

/// <summary>The resource has changed since the caller read it; the API answers 412 and writes nothing.</summary>
public sealed class StaleResourceException(string resource)
    : Exception($"The {resource} was changed since you read it. Get it again and repeat your change.");
