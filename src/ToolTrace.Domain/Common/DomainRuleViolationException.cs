namespace ToolTrace.Domain.Common;

/// <summary>
/// Thrown when an operation would break a business rule (for example, an illegal order status transition).
/// The API maps it to <c>409 Conflict</c> ProblemDetails whose detail names the rule (FR-5.2, FR-10.2).
/// </summary>
public sealed class DomainRuleViolationException : Exception
{
    public DomainRuleViolationException(string rule, string message)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Rule = rule;
    }

    /// <summary>A stable, machine-readable rule identifier such as <c>Order.InvalidTransition</c>.</summary>
    public string Rule { get; }
}
