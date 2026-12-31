using FluentValidation;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.RateLimiting;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Ui;

/// <summary>
/// The sign-in, sign-out and password form posts. A cookie can only be set on a real HTTP response, not over a circuit,
/// so these are plain form endpoints. They use the same password check as the API (<see cref="CredentialVerifier"/>:
/// lockout, no account enumeration) and the same rate limit.
/// </summary>
public static class AccountEndpoints
{
    public const string Path = "/account";

    public const string PasswordPath = Path + "/password";

    /// <summary>The <c>reason</c> for the password page when a start password led there.</summary>
    public const string StartReason = "start";

    private const string TypedEmailCookie = "ToolTrace.TypedEmail";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        // The antiforgery token is checked in the handler instead of by the middleware, so that a form from before a
        // restart (new protection keys) leads back to the page instead of a bare 400.
        RouteGroupBuilder account = app.MapGroup(Path).ExcludeFromDescription().DisableAntiforgery();

        account.MapPost("/login", SignInAsync)
            .AllowAnonymous()
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // Anonymous, because someone with a start password has no session yet; the form asks for that password instead.
        account.MapPost("/password", ChangePasswordAsync)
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

    /// <summary>
    /// The e-mail address of an attempt that led back to a form, so nobody has to type it again. A cookie carries it for
    /// a few minutes, because an address in a URL ends up in logs and histories.
    /// </summary>
    public static string? TypedEmail(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.Request.Cookies[TypedEmailCookie];
    }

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
            return Back(http, "/login", email, "error=expired", returnUrl);
        }

        LoginRequest request = new(email ?? "", password ?? "");
        if (!(await validator.ValidateAsync(request)).IsValid)
        {
            return Back(http, "/login", email, "error=invalid", returnUrl);
        }

        CredentialResult result = await credentials.VerifyAsync(request.Email, request.Password);
        if (result.User is not { } user)
        {
            return Back(http, "/login", email, "error=" + Reason(result), returnUrl);
        }

        // A start password signs nobody in: it only opens the form that replaces it.
        if (user.MustChangePassword)
        {
            return Back(http, "/password", email, "reason=" + StartReason, returnUrl);
        }

        return await BeginSessionAsync(http, signIn, user, returnUrl);
    }

    private static async Task<RedirectHttpResult> ChangePasswordAsync(
        HttpContext http,
        IAntiforgery antiforgery,
        [FromForm] string? email,
        [FromForm] string? currentPassword,
        [FromForm] string? newPassword,
        [FromForm] string? repeatPassword,
        [FromForm] string? reason,
        [FromForm] string? returnUrl,
        IValidator<ChangePasswordRequest> validator,
        PasswordChanger passwords,
        SignInManager<ApplicationUser> signIn,
        CancellationToken cancellationToken)
    {
        RedirectHttpResult Again(string code) =>
            Back(http, "/password", email, (reason == StartReason ? $"reason={StartReason}&" : "") + "error=" + code, returnUrl);

        if (!await antiforgery.IsRequestValidAsync(http))
        {
            return Again("expired");
        }

        // Typing mistakes are told before the current password is looked at, so they do not count as failed attempts.
        ChangePasswordRequest request = new(email ?? "", currentPassword ?? "", newPassword ?? "");
        if (request.NewPassword != (repeatPassword ?? ""))
        {
            return Again("repeat");
        }

        if (!(await validator.ValidateAsync(request, cancellationToken)).IsValid)
        {
            bool same = request.NewPassword.Length > 0 && request.NewPassword == request.CurrentPassword;
            return Again(same ? "same" : "invalid");
        }

        PasswordChangeResult result;
        try
        {
            result = await passwords.ChangeAsync(
                request.Email, request.CurrentPassword, request.NewPassword, cancellationToken);
        }
        catch (DomainRuleViolationException)
        {
            return Again("shared");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Again("again");
        }

        if (result.User is { } user)
        {
            // The new password ended every session of the account, this browser's too: begin a new one.
            return await BeginSessionAsync(http, signIn, user, returnUrl);
        }

        return Again(result.Refusal is { } refusal ? Reason(refusal) : "weak");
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

    private static string Reason(CredentialResult refusal) => refusal switch
    {
        { IsLockedOut: true } => "locked",
        { IsDeactivated: true } => "deactivated",
        _ => "invalid",
    };

    private static async Task<RedirectHttpResult> BeginSessionAsync(
        HttpContext http, SignInManager<ApplicationUser> signIn, ApplicationUser user, string? returnUrl)
    {
        http.Response.Cookies.Delete(TypedEmailCookie);
        await signIn.SignInAsync(user, isPersistent: false);
        return TypedResults.LocalRedirect(LocalPath(returnUrl));
    }

    /// <summary>Back to a form. The address says only why, as a code; what was typed is never part of it.</summary>
    private static RedirectHttpResult Back(HttpContext http, string page, string? email, string why, string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(email) && email.Length <= 256)
        {
            http.Response.Cookies.Append(TypedEmailCookie, email, new CookieOptions
            {
                HttpOnly = true,
                Secure = http.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                MaxAge = TimeSpan.FromMinutes(10),
            });
        }

        return TypedResults.LocalRedirect($"{page}?{why}&returnUrl={Uri.EscapeDataString(LocalPath(returnUrl))}");
    }
}
