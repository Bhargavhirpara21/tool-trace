namespace ToolTrace.Api.Common.Auth;

/// <summary>Section <c>Accounts</c>: who may have an account.</summary>
public sealed class AccountOptions
{
    public const string SectionName = "Accounts";

    /// <summary>
    /// Whether anyone who reaches the API may create an Operator account of their own (<c>POST /api/v1/auth/register</c>).
    /// Off unless it is switched on: in a company an Admin decides who gets an account (<c>/api/v1/users</c>). Development
    /// switches it on.
    /// </summary>
    public bool SelfRegistration { get; set; }
}
