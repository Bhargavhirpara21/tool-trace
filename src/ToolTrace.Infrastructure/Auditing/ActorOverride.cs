namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// Names the actor of work that runs outside an HTTP request, such as a click handled inside a Blazor circuit, where
/// <see cref="HttpContextCurrentUser"/> has no request to read. The value flows with the async call that set it and is
/// restored on dispose, so concurrent circuits cannot see each other's actor. Only server code sets it, from the
/// signed-in principal.
/// </summary>
public static class ActorOverride
{
    private static readonly AsyncLocal<string?> Current = new();

    /// <summary>The actor set for the current async call, or null.</summary>
    public static string? UserId => Current.Value;

    public static IDisposable ActAs(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        string? previous = Current.Value;
        Current.Value = userId;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
