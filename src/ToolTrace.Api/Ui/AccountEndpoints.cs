using FluentValidation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ToolTrace.Api.Common.RateLimiting;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Ui;

/// <summary>
/// The sign-in and sign-out form posts. A cookie can only be set on a real HTTP response, not over a circuit, so these
/// are plain form endpoints. Sign-in uses the same password check as the API (<see cref="CredentialVerifier"/>: lockout,
/// no account enumeration) and the same rate limit.
/// </summary>
public static class AccountEndpoints
{
    public const string Path = "/account";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        // The antiforgery token is checked in the handler instead of by the middleware, so that a form from before a
        // restart (new protection keys) leads back to the sign-in page instead of a bare 400.
        RouteGroupBuilder account = app.MapGroup(Path).ExcludeFromDescription().DisableAntiforgery();

        account.MapPost("/login", SignInAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        account.MapPost("/logout", SignOutAsync);

        return app;
    }

    /// <summary>
    /// A path on this site, or the dashboard: a return address must never leave the application. Only printable ASCII
    /// passes. Anything else cannot go into a Location header (a 500), and browsers drop tabs and newlines from an
    /// address, so what was checked would not be what gets opened. The framework's own return addresses are encoded.
    /// </summary>
    public static string LocalPath(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && returnUrl[0] == '/'
        && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
        && returnUrl.All(character => character is >= ' ' and <= '~')
            ? returnUrl
            : "/";

    private static async Task<RedirectHttpResult> SignInAsync(
        HttpContext http,
        IAntiforgery antiforgery,
        [FromForm] string? email,
        [FromForm] string? password,
        [FromForm] string? returnUrl,
        IValidator<LoginRequest> validator,
        CredentialVerifier credentials,
        SignInManager<ApplicationUser> signIn)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
        {
            return Failed("expired", returnUrl);
        }

        LoginRequest request = new(email ?? "", password ?? "");
        if (!(await validator.ValidateAsync(request)).IsValid)
        {
            return Failed("invalid", returnUrl);
        }

        CredentialResult result = await credentials.VerifyAsync(request.Email, request.Password);
        if (result.User is not { } user)
        {
            return Failed(result.IsLockedOut ? "locked" : "invalid", returnUrl);
        }

        await signIn.SignInAsync(user, isPersistent: false);
        return TypedResults.LocalRedirect(LocalPath(returnUrl));
    }

    private static async Task<RedirectHttpResult> SignOutAsync(
        HttpContext http, IAntiforgery antiforgery, SignInManager<ApplicationUser> signIn)
    {
        // A forged sign-out from another site is refused; the user stays signed in.
        if (!await antiforgery.IsRequestValidAsync(http))
        {
            return TypedResults.LocalRedirect("/");
        }

        await signIn.SignOutAsync();
        return TypedResults.LocalRedirect("/login");
    }

    private static RedirectHttpResult Failed(string error, string? returnUrl) =>
        TypedResults.LocalRedirect($"/login?error={error}&returnUrl={Uri.EscapeDataString(LocalPath(returnUrl))}");
}
