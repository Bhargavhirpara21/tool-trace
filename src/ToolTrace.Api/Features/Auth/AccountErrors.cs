using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ToolTrace.Api.Features.Auth;

/// <summary>What an <see cref="IdentityResult"/> means for the caller.</summary>
public static class AccountErrors
{
    /// <summary>
    /// Identity reports a lost optimistic-concurrency race as an error code. Thrown instead, it gets the same 409 as
    /// every other concurrent edit.
    /// </summary>
    public static void ThrowIfConcurrent(IdentityResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            throw new DbUpdateConcurrencyException("The account was changed by another request.");
        }
    }

    /// <summary>The address has an account already; the address is the user name too, so either check may notice.</summary>
    public static bool IsDuplicate(IdentityResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Errors.Any(error => error.Code
            is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName));
    }

    /// <summary>For a step that valid input cannot make fail.</summary>
    public static void EnsureSucceeded(IdentityResult result, string step)
    {
        ArgumentNullException.ThrowIfNull(result);
        ThrowIfConcurrent(result);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity failed to {step}: {string.Join("; ", result.Errors.Select(error => error.Code))}");
        }
    }
}
