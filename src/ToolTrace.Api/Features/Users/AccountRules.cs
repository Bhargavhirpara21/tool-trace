using FluentValidation;
using ToolTrace.Domain.Users;

namespace ToolTrace.Api.Features.Users;

/// <summary>The input rules of accounts, in one place.</summary>
public static class AccountRules
{
    /// <summary>The name of one of the three roles, exactly as listed.</summary>
    public static IRuleBuilderOptions<T, string?> MustBeRole<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(role => role is not null && RoleNames.All.Contains(role, StringComparer.Ordinal))
            .WithMessage($"Role must be one of: {string.Join(", ", RoleNames.All)}.");

    /// <summary>
    /// An address that Identity accepts as a sign-in name. Its own check would refuse the rest later, with a message
    /// about user names, which nobody here ever sees.
    /// </summary>
    public static IRuleBuilderOptions<T, string?> MustBeSignInEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule.NotEmpty().WithMessage("Enter an e-mail address.")
            .EmailAddress().WithMessage("This is not an e-mail address.")
            .MaximumLength(256)
            .Matches("^[A-Za-z0-9._@+-]*$")
            .WithMessage("An e-mail address here has only the letters a to z, digits and the characters . _ + -");
}
